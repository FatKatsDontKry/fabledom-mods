using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // Where a production worker fetches his supplies: the most goods for the walk (Jess, 2026-11-28: "I think I've figured
    // out how to make workers suck so much less in this game", his two ranges, then one rule in their place, "build it").
    //
    // The game has two fetch steps. CanFindStorageWithResource (one good, fixed in the step: the mason's, the tailor's,
    // the miller's, the pig keeper's) takes, of the stores within the step's reach of the workplace (15 squares), the one
    // holding most of the good, and with none in reach the nearest anywhere. CanFindStorageWithMissingResource (whatever
    // the workplace has room for: the confectioner's and others) takes in reach a store marked to be emptied, else the one
    // with the largest stock of everything, and beyond reach an emptying one, else the nearest. Either way a scrap in
    // reach beats a full load a square outside it, and beyond reach the nearest wins however little it holds.
    //
    // Here, for both: every store that qualifies by the game's own test (its least amount, what may be taken) is weighed
    // as one list, near and far alike, and he goes to the one that gives the most goods a square walked: the load he would
    // take there (what the store has of the good, what he can carry, what his workplace has room for, the least of the
    // three) over the squares from his workplace to it, by the game's measure of reach, no walk counted shorter than 5
    // squares (so a scrap next door does not beat a load a little further off). Equal, the nearer. In the second step the
    // good counted at a store is the one the game would have him take there (the one his workplace has most room for).
    // A store marked to be emptied counts twice over in that measure, for both steps (Jess, 2026-11-28: "can we just make
    // emptying a store have twice as much weight like slop for everyone?"): he walks up to twice as far to help drain
    // it, and never across the town for a scrap. The game put such a store first whatever it held and however far, in
    // the second step only; as first built here it came first within the step's reach.
    //
    // How: the step's reach is set past the whole map for the length of its search, so the game's own list of stores "in
    // reach" is every store that qualifies, and its two choosers (the store being emptied, the store with most) are
    // answered here. The reach is put back whatever happens. It replaces the rule of 2026-11-23 (the nearest store in
    // reach with a full load, NearestFullLoad).
    //
    // Left to the game, as then (Jess, 2026-11-23): the haulers of the general stores (stockpile, granary and town shop
    // workers, whose "largest stock first" keeps the fullest producer from clogging), the marketeers, the heads of
    // households and condominiums, the palace keepers, the Inn's and the Cafe's, and the Library.
    [HarmonyPatch]
    internal static class BestTrip
    {
        private const float LeastWalk = 5f, EmptyingTimes = 2f;
        private const int Everywhere = 1000000;
        private static readonly Type EntryType = typeof(CanFindStorageWithMissingResource).GetNestedType("ResourceCapacitiesStorage", BindingFlags.NonPublic);
        private static readonly FieldInfo EntryCapacity = EntryType?.GetField("resourceCapacity", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo Capacities = AccessTools.Method(typeof(CanFindStorageWithMissingResource), "GetOriginStorageCapacities");
        private static int logs, faults;

        private static readonly HashSet<string> GameRule = new HashSet<string>
        {
            "stockpileWorker", "granaryWorker", "townShopKeeper", "marketeer", "headOfHousehold", "headOfCondominium", "palaceKeeper", "innKeeper", "cafeWorker"
        };
        private static readonly HashSet<string> GameRulePlaces = new HashSet<string> { "Library" };

        // the search in hand
        private static bool on; private static Worker who; private static Storage origin; private static int trueReach; private static string oneKey;

        private static bool InScope(Worker w, Storage originStorage)
        {
            if (w == null || originStorage == null || originStorage.isGeneralStorage || originStorage.granary != null || originStorage.stockpileLot != null) return false;
            string trade = null; try { trade = w.GetProfessionKey(); } catch { }
            if (trade != null && GameRule.Contains(trade)) return false;
            string place = null;
            try { place = w.workPlace != null && w.workPlace.worldObject != null && w.workPlace.worldObject.data != null ? w.workPlace.worldObject.data.name : null; } catch { }
            return place == null || !GameRulePlaces.Contains(place);
        }

        private static int Squares(Storage a, Storage b)
        {
            try { var ca = a.gridObject.GetFirstObjectCell().coord; var cb = b.gridObject.GetFirstObjectCell().coord; return GridManager.DistanceBetweenCells(ca.x, cb.x, ca.z, cb.z); }
            catch { return Mathf.RoundToInt(Vector3.Distance(a.transform.position, b.transform.position) / 10f); }
        }

        private static int Carry(string key)
        {
            try { var rd = DataManager.Instance.GetResourceDataFromKey(key); return rd != null ? rd.GetCarryCapacity(who.GetProfessionData()) : 0; } catch { return 0; }
        }

        // --- the step with one good -----------------------------------------------------------------------------------------
        [HarmonyPatch(typeof(CanFindStorageWithResource), "GetBestStorageSource"), HarmonyPrefix]
        private static void OneGoodBegins(CanFindStorageWithResource __instance, Worker ___worker, Storage ___originStorage, out int __state)
        {
            __state = -1;
            try
            {
                if (__instance == null || __instance.resourceData == null || !InScope(___worker, ___originStorage)) return;
                __state = __instance.reach; __instance.reach = Everywhere;
                on = true; who = ___worker; origin = ___originStorage; trueReach = __state; oneKey = __instance.resourceData.key;
            }
            catch { }
        }
        [HarmonyPatch(typeof(CanFindStorageWithResource), "GetBestStorageSource"), HarmonyFinalizer]
        private static Exception OneGoodEnds(CanFindStorageWithResource __instance, int __state, Exception __exception)
        {
            if (__state >= 0) { try { __instance.reach = __state; } catch { } on = false; oneKey = null; }
            return __exception;
        }
        [HarmonyPatch(typeof(CanFindStorageWithResource), "GetStorageWithMostResource"), HarmonyPrefix]
        private static bool OneGoodChoice(List<Storage> storages, ref Storage __result)
        {
            if (!on || oneKey == null) return true;
            try
            {
                var best = Choose(storages, null);
                if (best == null) return true;
                __result = best;
                return false;
            }
            catch (Exception ex) { if (faults++ < 4) Plugin.Log.LogWarning("[fetch] the most for the walk (one good): " + ex.Message); return true; }
        }

        // --- the step with whatever the workplace has room for ---------------------------------------------------------------
        [HarmonyPatch(typeof(CanFindStorageWithMissingResource), "GetBestStorageSource"), HarmonyPrefix]
        private static void AnyGoodBegins(CanFindStorageWithMissingResource __instance, Worker ___worker, Storage ___originStorage, out int __state)
        {
            __state = -1;
            try
            {
                if (__instance == null || EntryCapacity == null || Capacities == null || !InScope(___worker, ___originStorage)) return;
                __state = __instance.reach; __instance.reach = Everywhere;
                on = true; who = ___worker; origin = ___originStorage; trueReach = __state; oneKey = null;
            }
            catch { }
        }
        [HarmonyPatch(typeof(CanFindStorageWithMissingResource), "GetBestStorageSource"), HarmonyFinalizer]
        private static Exception AnyGoodEnds(CanFindStorageWithMissingResource __instance, int __state, Exception __exception)
        {
            if (__state >= 0) { try { __instance.reach = __state; } catch { } on = false; }
            return __exception;
        }
        // a store marked to be emptied is not put first: it is weighed with the rest, twice over (Choose)
        [HarmonyPatch(typeof(CanFindStorageWithMissingResource), "GetStorageBeingEmptied"), HarmonyPrefix]
        private static bool EmptyingIsWeighed(ref Storage __result)
        {
            if (!on || oneKey != null) return true;
            __result = null;
            return false;
        }
        [HarmonyPatch(typeof(CanFindStorageWithMissingResource), "GetStorageWithMostResource"), HarmonyPrefix]
        private static bool AnyGoodChoice(CanFindStorageWithMissingResource __instance, List<Storage> storages, ref Storage __result)
        {
            if (!on || oneKey != null) return true;
            try
            {
                var wanted = Capacities.Invoke(__instance, null) as IList;   // what the workplace has room for, net of loads on their way (OverflowFix)
                if (wanted == null || wanted.Count == 0) return true;
                var best = Choose(storages, wanted);
                if (best == null) return true;
                __result = best;
                return false;
            }
            catch (Exception ex) { if (faults++ < 4) Plugin.Log.LogWarning("[fetch] the most for the walk: " + ex.Message); return true; }
        }

        // The store that gives the most goods a square walked; with nothing to weigh, the nearest (never the game's "largest
        // stock", which with the reach thrown open would be the largest on the whole map).
        private static Storage Choose(List<Storage> storages, IList wanted)
        {
            if (storages == null || storages.Count == 0) return null;
            Storage best = null, nearest = null; float bestScore = -1f; int bestD = int.MaxValue, nearestD = int.MaxValue, bestLoad = 0, nearestLoad = 0; string bestKey = null;
            for (int s = 0; s < storages.Count; s++)
            {
                var st = storages[s];
                if (st == null) continue;
                string key = oneKey; int room = 0, have = 0;
                if (wanted == null)
                {
                    have = st.GetResourceAvailable(key);
                    room = origin.GetRemainingCapacity(key);
                }
                else
                {
                    // the good he would take at this store, by the game's own choice: the one the workplace has most room for
                    key = null;
                    for (int i = 0; i < wanted.Count; i++)
                    {
                        var cap = (ResourceCapacity)EntryCapacity.GetValue(wanted[i]);
                        int a = st.GetResourceAvailable(cap.key);
                        if (a > 0 && cap.amount > room && st.IsResourceRetrievableAndUnlocked(cap.key)) { key = cap.key; room = cap.amount; have = a; }
                    }
                    if (key == null) continue;
                }
                int load = Mathf.Min(have, room);
                int carry = Carry(key);
                if (carry > 0) load = Mathf.Min(load, carry);
                int d = Squares(origin, st);
                if (d < nearestD) { nearestD = d; nearest = st; nearestLoad = load; }
                if (load <= 0) continue;
                float score = load / Mathf.Max(LeastWalk, d);
                if (st.isBeingEmptied) score *= EmptyingTimes;
                if (score > bestScore || (score == bestScore && d < bestD)) { bestScore = score; best = st; bestD = d; bestLoad = load; bestKey = key; }
            }
            if (best == null) best = nearest;
            if (best != null && logs++ < 1)   // one a session: the rule is seen in every log since 2026-11-28
            {
                string trade = "a worker", site = "his workplace", store = best.name, other = "";
                try { trade = "a " + who.GetProfessionKey(); } catch { }
                try { if (origin.worldObject != null && origin.worldObject.data != null) site = origin.worldObject.data.name; } catch { }
                try { if (best.worldObject != null && best.worldObject.data != null) store = best.worldObject.data.name; } catch { }
                try { if (nearest != null && nearest != best) other = $"; the nearest, {(nearest.worldObject != null && nearest.worldObject.data != null ? nearest.worldObject.data.name : nearest.name)} at {nearestD}, would have given {nearestLoad}"; } catch { }
                if (Plugin.Details.Value) Plugin.Log.LogInfo($"[fetch] {trade} of {site} goes {bestD} square(s) to {store} for {bestLoad} {bestKey}: the most for the walk of {storages.Count} store(s) with some ({Mathf.Max(0f, bestScore):0.##} a square{(best.isBeingEmptied ? ", counted twice: it is being emptied" : "")}, no walk counted under {LeastWalk:0}; the step's reach is {trueReach}){other}.");
            }
            return best;
        }
    }
}
