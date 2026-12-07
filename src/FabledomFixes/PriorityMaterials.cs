using System;
using System.Collections.Generic;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // Priority keeps its materials (Jess, 2026-11-23: "can we make it so that laborers won't take limited rss to
    // unprioritized buildings?"; the rule as agreed: "you have designed it just right").
    //
    // The game's priority box only orders the laborers' choice of site (CanFindConstruction: the nearest ticked site
    // that can be worked, else the nearest of the rest). It keeps nothing back: once the ticked site's few spots are
    // taken, every other laborer goes to an unticked site and carries off the same planks. Here an unticked site may
    // take of a material only what there is beyond what the ticked sites still lack (not delivered, not on its way).
    // A ticked Chancery lacking 30 plank with 25 to be had: nobody else gets plank; with 45, the others may take 15.
    // With nothing ticked, or nothing lacking, nothing changes.
    //
    // How: to an unticked site a kept material looks out of stock, which is a state the game already handles. All three
    // places where a laborer weighs a site's needs ask Constructable.GetMaterialRoomLeft (CanFindConstruction's
    // AreResourcesAvailable, CanFindMaterialSource's FindStorage and GetResourceToPickup), so inside those two tasks'
    // OnUpdate, and only there, the answer for an unticked site is cut to what it may take. The site's panel and
    // everything else that asks get the true figure. A load already carried is not touched.
    //
    // "To be had" is the smaller of the game's own count (the kingdom's stock less what is promised, read at the moment)
    // and what stands in stores a laborer may fetch from (counted with the lack, twice a second).
    // Rivals' raid repairs are ticked by Rivals itself, so they count as ticked here and their bill is what they lack.
    [HarmonyPatch]
    internal static class PriorityMaterials
    {
        private static int scope;
        private static bool counting;
        private static float countedAt = -10f;
        private static readonly Dictionary<string, int> lack = new Dictionary<string, int>();
        private static readonly Dictionary<string, int> fetchable = new Dictionary<string, int>();
        private static readonly Dictionary<string, string> forWhom = new Dictionary<string, string>();
        private static readonly HashSet<string> said = new HashSet<string>();
        private static int logs;
        private const int MaxLogs = 40;

        [HarmonyPatch(typeof(CanFindConstruction), nameof(CanFindConstruction.OnUpdate)), HarmonyPrefix]
        private static void SiteSearchBegins() { scope++; }
        [HarmonyPatch(typeof(CanFindConstruction), nameof(CanFindConstruction.OnUpdate)), HarmonyFinalizer]
        private static Exception SiteSearchEnds(Exception __exception) { if (scope > 0) scope--; return __exception; }
        [HarmonyPatch(typeof(CanFindMaterialSource), nameof(CanFindMaterialSource.OnUpdate)), HarmonyPrefix]
        private static void SourceSearchBegins() { scope++; }
        [HarmonyPatch(typeof(CanFindMaterialSource), nameof(CanFindMaterialSource.OnUpdate)), HarmonyFinalizer]
        private static Exception SourceSearchEnds(Exception __exception) { if (scope > 0) scope--; return __exception; }

        // Last of the postfixes on this method (Rivals has two that set a repair's and a feast's own figures).
        [HarmonyPatch(typeof(Constructable), nameof(Constructable.GetMaterialRoomLeft)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
        private static void Kept(Constructable __instance, string key, ref int __result)
        {
            if (raw || scope <= 0 || counting || __result <= 0 || __instance == null || __instance.isPrioritized) return;
            try
            {
                Count();
                if (lack.Count == 0) return;
                int wanted;
                if (!lack.TryGetValue(key, out wanted) || wanted <= 0) return;
                int stock = GlobalAvailable(key);
                int inStores;
                if (fetchable.TryGetValue(key, out inStores) && inStores < stock) stock = inStores;
                int may = Mathf.Clamp(stock - wanted, 0, __result);
                if (may >= __result) return;
                if (said.Add(key) && logs++ < MaxLogs)
                {
                    string site = __instance.worldObject != null && __instance.worldObject.data != null ? __instance.worldObject.data.name : __instance.name;
                    string whom; forWhom.TryGetValue(key, out whom);
                    if (Plugin.Details.Value) Plugin.Log.LogInfo($"[priority] {key} is kept for the prioritized sites: {stock} to be had, they still lack {wanted} ({whom}); an unprioritized {site} that lacks {__result} may take {may} now. Said once for {key} until no prioritized site lacks it.");
                }
                __result = may;
            }
            catch (Exception ex) { if (logs++ < MaxLogs) Plugin.Log.LogWarning("[priority] keeping materials: " + ex.Message); }
        }

        // What a site still has to be brought of a material (what it lacks, less what is on its way), whoever asks and
        // from wherever: the kept share is not taken off. Rivals' own figures for a repair or a feast are in it.
        private static bool raw;
        internal static int TrueRoom(Constructable c, string key)
        {
            if (c == null) return 0;
            bool was = raw; raw = true;
            try { return c.GetMaterialRoomLeft(key, true); }
            finally { raw = was; }
        }

        internal static int GlobalAvailable(string key)
        {
            var g = DataManager.Instance.gameData.globalResources;
            for (int i = 0; i < g.Count; i++)
                if (g[i] != null && g[i].key == key) return g[i].GetAvailable();
            return 0;
        }

        // What the ticked sites that can be supplied now still lack, by material, and what a laborer could fetch of each.
        private static void Count()
        {
            if (Time.unscaledTime - countedAt < 0.5f) return;
            countedAt = Time.unscaledTime;
            lack.Clear(); fetchable.Clear(); forWhom.Clear();
            counting = true;
            try
            {
                var all = Constructable.Instances;
                for (int i = 0; i < all.Count; i++)
                {
                    var c = all[i];
                    if (c == null || !c.isPrioritized || c.isConstructionComplete) continue;
                    var pl = c.GetComponent<Placeable>();
                    if (pl == null || !pl.hasBeenConfirmed || !c.IsConstructionAllowed()) continue;
                    var mats = c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.material : null;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Count; m++)
                    {
                        if (mats[m] == null || mats[m].resourceData == null) continue;
                        string key = mats[m].resourceData.key;
                        int room = c.GetMaterialRoomLeft(key, true);
                        if (room <= 0) continue;
                        int had; lack.TryGetValue(key, out had); lack[key] = had + room;
                        string names; forWhom.TryGetValue(key, out names);
                        string name = c.worldObject.data.name;
                        if (string.IsNullOrEmpty(names)) forWhom[key] = name;
                        else if (names.Length < 80 && names.IndexOf(name, StringComparison.Ordinal) < 0) forWhom[key] = names + ", " + name;
                    }
                }
                if (lack.Count > 0)
                {
                    var stores = Storage.RetrievableInstances;
                    foreach (var key in lack.Keys)
                    {
                        int sum = 0;
                        for (int s = 0; s < stores.Count; s++)
                        {
                            var st = stores[s];
                            if (st == null || !st.IsResourceRetrievableAndUnlocked(key)) continue;
                            int a = st.GetResourceAvailable(key);
                            if (a > 0) sum += a;
                        }
                        fetchable[key] = sum;
                    }
                }
                if (said.Count > 0)
                {
                    List<string> freed = null;
                    foreach (var key in said)
                        if (!lack.ContainsKey(key)) { if (freed == null) freed = new List<string>(); freed.Add(key); }
                    if (freed != null)
                        foreach (var key in freed)
                        {
                            said.Remove(key);
                            if (logs++ < MaxLogs) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[priority] {key} is free for every site again: no prioritized site lacks it.");
                        }
                }
            }
            catch (Exception ex) { if (logs++ < MaxLogs) Plugin.Log.LogWarning("[priority] counting what the prioritized sites lack: " + ex.Message); }
            finally { counting = false; }
        }
    }
}
