using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // Log lines only; nothing here changes the game. Jess, 2026-11-30: "there's 20 reserved for workers that no workers
    // are ever picking up ... normally when it is reserved it goes into parentheses super script and this is not doing
    // that", "there are 20 sitting in a scriptorium that no one can access. It's not just a HUD bug", then "build all the
    // log lines you want, and pull the unproven fix".
    //
    // What is known (read in the code): the kingdom keeps a record of each resource (gameData.globalResources: amount and
    // reserved); every kingdom-level check asks amount - reserved; a store keeps its own amount and reserved. In play a
    // promise to a worker takes goods off the record's amount (Storage.Reserve with alterGlobal) and the record's own
    // reserved is written by one thing only, the recount at a load (GameData.CheckGlobalResources).
    // What is not known: where the record parts from the stores, so that goods lying free in a store cannot be had.
    //
    // So, for every resource:
    //  - every change to the record, and every change to the amount or the promises of a store that gives the resource
    //    out (or of any store, if the record is told of it), is entered in a ledger under what was done, where, and who
    //    called it (the nearest callers on the stack), and counted. A worker's hands and a shelf that gives nothing out
    //    are left out when the record is not told: they cannot move the record or the free stock.
    //  - at each look (ten seconds after a load, then every minute of play) the record is set beside the stores' free
    //    stock; one line when the list of resources that disagree changes, and for a resource whose gap MOVED since the
    //    last look, the ledger of that minute: the calls that moved it are among them (log a0a89e9d: coal 28, bread 18,
    //    armament 10 and plank 10 free in stores and not in the count by the end of one session, scrolls never).
    // And for the watched resource (scrolls) the whole picture at each look that finds something new: what the record
    // says, each store by name with promised and free, what lies where it is not given out, who holds a promise and at
    // which store, and its ledger.
    [HarmonyPatch]
    internal static class ResourceLedger
    {
        private static readonly HashSet<string> Watched = new HashSet<string> { "scroll" };
        private const int MaxLines = 600, MaxMovesAKey = 6, MaxMovesALook = 5, MaxLedgerLines = 16;
        private const float LookEverySeconds = 60f, FirstLookAfterSeconds = 10f;

        private sealed class Entry { public int Count; public long Sum; }
        private static readonly Dictionary<string, Dictionary<string, Entry>> ledger = new Dictionary<string, Dictionary<string, Entry>>();
        private static readonly Dictionary<string, int> lastGap = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> movesSaid = new Dictionary<string, int>();
        private static bool gapsKnown;
        private static readonly Dictionary<string, string> lastState = new Dictionary<string, string>();
        private static string lastDisagree = "";
        private static int lines, faults;
        private static float nextLook = -1f;
        private static bool loadedSeen;

        private static bool Watching(string key) => key != null && lines < MaxLines && key != "coin" && key != "feastSupplies";
        // A store's change matters to the count or to the free stock if the record is told of it or the store gives the resource out.
        private static bool Matters(Storage st, string key, bool told)
        {
            if (!Watching(key)) return false;
            if (told) return true;
            try { return st != null && st.IsResourceRetrievable(key); } catch { return false; }
        }
        private static string Gives(Storage st, string key)
        {
            try { return st != null && st.IsResourceRetrievable(key) ? "which gives it out" : "which does NOT give it out"; } catch { return "?"; }
        }

        // The nearest callers, nearest first. A method Harmony has patched shows as "DMD<Type::Method>": the name inside is kept.
        private static string Callers()
        {
            try
            {
                var frames = new System.Diagnostics.StackTrace(2, false).GetFrames();
                if (frames == null) return "?";
                var names = new List<string>();
                foreach (var fr in frames)
                {
                    var m = fr.GetMethod(); if (m == null) continue;
                    if (m.DeclaringType == typeof(ResourceLedger)) continue;
                    string n = m.Name ?? "";
                    int lt = n.IndexOf('<'), gt = n.LastIndexOf('>');
                    if (n.StartsWith("DMD") && lt >= 0 && gt > lt) n = n.Substring(lt + 1, gt - lt - 1).Replace("::", ".");
                    else if (m.DeclaringType != null) n = m.DeclaringType.Name + "." + n;
                    if (n.StartsWith("Nielsen.")) n = n.Substring(8);
                    if (names.Count > 0 && names[names.Count - 1] == n) continue;   // the patched method and its wrapper
                    names.Add(n);
                    if (names.Count >= 6) break;
                }
                return names.Count == 0 ? "?" : string.Join(" < ", names);
            }
            catch { return "?"; }
        }

        private static string Place(Storage st)
        {
            try
            {
                if (st == null) return "no store";
                if (st.GetComponent<Worker>() != null) return "a worker's hands";
                var wo = st.GetComponent<WorldObject>();
                return wo != null && wo.data != null ? wo.data.name : st.name;
            }
            catch { return "?"; }
        }

        private static void Note(string key, string what, int amount)
        {
            try
            {
                string sig = what + ", called by " + Callers();
                if (!ledger.TryGetValue(key, out var book)) { book = new Dictionary<string, Entry>(); ledger[key] = book; }
                if (!book.TryGetValue(sig, out var e)) { e = new Entry(); book[sig] = e; }
                e.Count++; e.Sum += amount;
            }
            catch (Exception ex) { if (faults++ < 3) Plugin.Log.LogWarning("[ledger] note: " + ex.Message); }
        }

        // --- the kingdom's record ---------------------------------------------------------------------------------

        [HarmonyPatch(typeof(Utils_Resources), nameof(Utils_Resources.AddMaterialToGlobalStorage)), HarmonyPrefix]
        private static void RecordUp(string key, int amount) { if (Watching(key)) Note(key, "the kingdom's count up", amount); }

        [HarmonyPatch(typeof(Utils_Resources), nameof(Utils_Resources.RemoveMaterialFromGlobalStorage)), HarmonyPrefix]
        private static void RecordDown(string key, int amount) { if (Watching(key)) Note(key, "the kingdom's count down", amount); }

        // --- a store ----------------------------------------------------------------------------------------------

        [HarmonyPatch(typeof(Storage), nameof(Storage.Store), new Type[] { typeof(string), typeof(int), typeof(bool), typeof(bool) }), HarmonyPrefix]
        private static void StoreIn(Storage __instance, string key, int amount, bool alterGlobalStorage)
        { if (Matters(__instance, key, alterGlobalStorage)) Note(key, $"put into {Place(__instance)}, {Gives(__instance, key)} ({(alterGlobalStorage ? "the count told" : "the count not told")})", amount); }

        [HarmonyPatch(typeof(Storage), nameof(Storage.Remove)), HarmonyPrefix]
        private static void StoreOut(Storage __instance, string key, int amount, bool alterGlobalStorage)
        { if (Matters(__instance, key, alterGlobalStorage)) Note(key, $"taken out of {Place(__instance)}, {Gives(__instance, key)} ({(alterGlobalStorage ? "the count told" : "the count not told")})", amount); }

        [HarmonyPatch(typeof(Storage), nameof(Storage.Reserve)), HarmonyPrefix]
        private static void Promise(Storage __instance, string key, int amount, bool alterGlobal)
        { if (Matters(__instance, key, alterGlobal)) Note(key, $"promised at {Place(__instance)}, {Gives(__instance, key)} ({(alterGlobal ? "the count told" : "the count not told")})", amount); }

        [HarmonyPatch(typeof(Storage), nameof(Storage.ClearReserve)), HarmonyPrefix]
        private static void PromiseEnds(Storage __instance, string key, int amount, bool alterGlobal)
        { if (Matters(__instance, key, alterGlobal)) Note(key, $"a promise ended at {Place(__instance)}, {Gives(__instance, key)} ({(alterGlobal ? "the count told" : "the count not told")})", amount); }

        // --- the load's recount -----------------------------------------------------------------------------------

        [HarmonyPatch(typeof(GameData), "CheckGlobalResources"), HarmonyPostfix]
        private static void AfterTheRecount(GameData __instance)
        {
            try
            {
                if (__instance == null || __instance.globalResources == null) return;
                var with = __instance.globalResources.Where(g => g != null && g.reserved > 0 && g.key != "coin" && g.key != "feastSupplies").Select(g => $"{g.key} {g.amount} with {g.reserved} reserved").ToList();
                Plugin.Log.LogInfo("[ledger] The load's recount of the kingdom's count, the resources it gave a 'reserved' of their own: " + (with.Count == 0 ? "none." : string.Join("; ", with) + "."));
                ledger.Clear(); lastState.Clear(); lastDisagree = ""; lastGap.Clear(); gapsKnown = false;
                foreach (var key in Watched) Look(key, "straight after the load's recount", force: true);
                nextLook = Time.realtimeSinceStartup + FirstLookAfterSeconds; loadedSeen = true;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[ledger] the load's recount: " + ex.Message); }
        }

        // --- the look ---------------------------------------------------------------------------------------------

        internal static void Tick()
        {
            if (!loadedSeen || lines >= MaxLines || Time.realtimeSinceStartup < nextLook) return;
            if (DataManager.Instance == null || !DataManager.Instance.isLoadComplete || DataManager.Instance.gameData == null) return;
            if (Time.timeScale <= 0f) return;   // paused: nothing moved
            nextLook = Time.realtimeSinceStartup + LookEverySeconds;
            foreach (var key in Watched) Look(key, "a look", force: false);
            Disagreeing();
            ledger.Clear();   // each look reads the minute before it
        }

        private static SaveableResourceAmountData Entry_(Storage st, string key)
        {
            var l = st.resourcesStored; if (l == null) return null;
            for (int i = 0; i < l.Count; i++) if (l[i] != null && l[i].key == key) return l[i];
            return null;
        }

        private static void Look(string key, string when, bool force)
        {
            var gd = DataManager.Instance != null ? DataManager.Instance.gameData : null;
            if (gd == null || gd.globalResources == null) return;
            var g = gd.globalResources.FirstOrDefault(x => x != null && x.key == key);
            if (g == null) { if (force) Plugin.Log.LogInfo($"[ledger] {key}: the kingdom keeps no count of it ({when})."); return; }

            int held = 0, promised = 0, elsewhere = 0, hands = 0, doubles = 0;
            var givers = new List<string>(); var others = new List<string>();
            foreach (var st in Storage.AllInstances)
            {
                if (st == null) continue;
                var e = Entry_(st, key);
                if (e == null || (e.amount <= 0 && e.reserved <= 0)) continue;
                int entries = st.resourcesStored.Count(x => x != null && x.key == key);
                if (entries > 1) doubles++;
                string twice = entries > 1 ? $", {entries} entries for it in this store" : "";
                if (st.GetComponent<Worker>() != null) { hands += e.amount; continue; }
                bool gives = false, unlocked = false, listed = false;
                try { gives = st.IsResourceRetrievable(key); unlocked = st.IsResourceRetrievableAndUnlocked(key); listed = Storage.RetrievableInstances.Contains(st); } catch { }
                if (gives)
                {
                    held += e.amount; promised += e.reserved;
                    givers.Add($"{Place(st)} {e.amount} ({e.reserved} promised, {e.amount - e.reserved} free{(unlocked ? "" : ", LOCKED")}{(listed ? "" : ", NOT among the stores workers fetch from")}{twice})");
                }
                else { elsewhere += e.amount; others.Add($"{Place(st)} {e.amount}{(e.reserved > 0 ? $" ({e.reserved} promised)" : "")}{twice}"); }
            }
            int free = held - promised, byRecord = g.amount - g.reserved;

            var holders = new List<string>();
            foreach (var w in Worker.Instances)
            {
                if (w == null || w.resourceReservations == null) continue;
                foreach (var r in w.resourceReservations)
                {
                    if (r == null || r.key != key) continue;
                    string who = "?"; try { who = w.unit != null ? w.unit.GetLocalizedBirthName() : w.name; } catch { }
                    string trade = "?"; try { trade = w.GetProfessionKey(); } catch { }
                    holders.Add($"{who} ('{trade}') {r.amount} at {(r.storage != null ? Place(r.storage) : "NO STORE (its id " + r.storageGuid + ")")}{(r.alterGlobal ? "" : ", made without telling the count")}");
                }
            }

            string state = $"the kingdom's count {g.amount}, its own reserved {g.reserved}, so {byRecord} to be had by any check of the kingdom's; "
                + $"the stores that give it out hold {held}, {promised} promised, {free} free"
                + (givers.Count > 0 ? ": " + string.Join("; ", givers) : "")
                + $". Where it is not given out: {(others.Count > 0 ? string.Join("; ", others) : "none")}; in workers' hands {hands}. "
                + $"Promises held by workers: {(holders.Count > 0 ? string.Join("; ", holders) : "none")}. "
                + (byRecord == free ? "The count and the stores AGREE." : $"The count and the stores DISAGREE: {free} lie free and a check of the kingdom's finds {byRecord} ({(byRecord < free ? (free - byRecord) + " cannot be had" : (byRecord - free) + " more than there are")}).")
                + (doubles > 0 ? $" {doubles} store(s) hold more than one entry for it." : "");

            string book = Book(key, 40);

            bool same = lastState.TryGetValue(key, out var was) && was == state;
            if (!force && same && book.Length == 0) return;
            lastState[key] = state;
            lines++;
            Plugin.Log.LogInfo($"[ledger] {key}, {when}: {(same ? "as at the last look" : state)}"
                + (book.Length > 0 ? " Since the last look:" + book : " Nothing touched it since the last look.")
                + (lines == MaxLines ? " (the ledger's last line this session)" : ""));
        }

        // A resource's ledger since the last look, the largest sums first.
        private static string Book(string key, int most)
        {
            if (!ledger.TryGetValue(key, out var book) || book.Count == 0) return "";
            var sb = new StringBuilder(); int n = 0;
            foreach (var kv in book.OrderByDescending(x => x.Value.Sum))
            {
                if (n++ >= most) { sb.Append("\n    and ").Append(book.Count - most).Append(" more kind(s) of change, smaller"); break; }
                sb.Append("\n    ").Append(kv.Value.Count).Append(" time(s), ").Append(kv.Value.Sum).Append(" in all: ").Append(kv.Key);
            }
            return sb.ToString();
        }

        // Every resource whose record does not agree with the stores, said when the list changes; and for one whose gap
        // moved since the last look, that minute's ledger.
        private static void Disagreeing()
        {
            var gd = DataManager.Instance.gameData;
            var free = new Dictionary<string, int>();
            foreach (var st in Storage.AllInstances)
            {
                if (st == null || st.resourcesStored == null || st.GetComponent<Worker>() != null) continue;
                foreach (var e in st.resourcesStored)
                {
                    if (e == null || e.key == null) continue;
                    bool gives = false; try { gives = st.IsResourceRetrievable(e.key); } catch { }
                    if (!gives) continue;
                    free.TryGetValue(e.key, out int f); free[e.key] = f + e.amount - e.reserved;
                }
            }
            var parts = new List<string>(); var wrong = new List<string>(); int movesNow = 0;
            foreach (var g in gd.globalResources)
            {
                if (g == null || g.key == "coin" || g.key == "feastSupplies") continue;
                if (g.key == "research") continue;   // the Library's own product (Rivals): kept on its shelf and never given out, so it read as "174 more than there are" at every look
                free.TryGetValue(g.key, out int f);
                int byRecord = g.amount - g.reserved;
                int gap = byRecord - f;   // under 0: goods free in stores that the count does not have; over 0: the count has more than lie free
                bool known = lastGap.TryGetValue(g.key, out int before);
                lastGap[g.key] = gap;
                if (gapsKnown && gap != (known ? before : 0) && lines < MaxLines && movesNow < MaxMovesALook)
                {
                    movesSaid.TryGetValue(g.key, out int said);
                    if (said < MaxMovesAKey)
                    {
                        movesSaid[g.key] = said + 1; movesNow++; lines++;
                        string book = Book(g.key, MaxLedgerLines);
                        Plugin.Log.LogInfo($"[ledger] {g.key}: the gap between the count and the stores' free stock MOVED since the last look, from {(known ? before : 0)} to {gap} (count {g.amount}, reserved {g.reserved}, stores free {f}; under 0 is stock the count does not have). What touched it in that time:"
                            + (book.Length > 0 ? book : " nothing the ledger saw (a change made without the store's or the count's own methods)."));
                    }
                }
                if (byRecord == f && g.reserved == 0) continue;
                if (byRecord != f) wrong.Add($"{g.key} {byRecord - f}");
                parts.Add($"{g.key} count {g.amount}, reserved {g.reserved}, stores free {f}{(byRecord == f ? "" : byRecord < f ? $" ({f - byRecord} cannot be had)" : $" ({byRecord - f} more than there are)")}");
            }
            gapsKnown = true;
            // written again when a count stops matching, matches again or is out by another figure: not for a 'reserved' that only
            // comes and goes with the fetching, which made a line at every look in a small kingdom (log dac889cd: 13 in three months)
            string now = string.Join("; ", parts), state = string.Join("; ", wrong);
            if (state == lastDisagree) return;
            lastDisagree = state; lines++;
            Plugin.Log.LogInfo("[ledger] Every resource whose count carries a 'reserved' of its own or does not match the stores' free stock: " + (parts.Count == 0 ? "none." : now + "."));
        }
    }
}
