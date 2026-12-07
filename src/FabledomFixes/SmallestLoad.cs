using System;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // A laborer's smallest load (Jess, 2026-11-23: "can we make a laborers smallest load 3, except if the site requires
    // less than 3 to finish please?").
    //
    // The game looks for a store holding a full load of a material the site lacks and, finding none, takes a store that
    // holds one unit (CanFindMaterialSource.FindStorage); with planks coming off one Sawmill a laborer walks across the
    // town for one plank, again and again. Here a trip is made only for at least three of a material, or for all the
    // site still has to be brought of it when that is under three (what it lacks, less what is on its way).
    //
    // Three places must agree, or a laborer is given a site he then finds nothing to fetch for:
    //  - the two site tests (CanFindConstruction.AreResourcesAvailable and IsAnyPriorityConstructionAvailable's own), which
    //    pass a site when one unit of something it lacks exists in the kingdom: now when a load of at least the smallest
    //    can be had of one of its materials;
    //  - the choice of store (FindStorage): a full load first, as the game; else the nearest store holding the smallest
    //    load, not one unit;
    //  - what is picked up there (GetResourceToPickup): the first material of the site of which the store gives at least
    //    the smallest load.
    // What an unticked site may take while the ticked ones lack a material (PriorityMaterials) is counted in: its share
    // must itself reach the smallest load, measured against what the site truly lacks.
    [HarmonyPatch]
    internal static class SmallestLoad
    {
        internal const int Least = 3;
        private static int said;

        // The smallest load worth a trip for this site and material: three, or all it still has to be brought if less.
        internal static int LeastFor(Constructable c, string key)
        {
            int need = PriorityMaterials.TrueRoom(c, key);
            return need <= 0 ? 0 : Mathf.Min(Least, need);
        }

        // Whether a load of at least the smallest can be had now of one of the site's materials (the site test).
        internal static bool Enough(Constructable c)
        {
            var mats = c != null && c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.material : null;
            if (mats == null) return false;
            for (int i = 0; i < mats.Count; i++)
            {
                if (mats[i] == null || mats[i].resourceData == null) continue;
                string key = mats[i].resourceData.key;
                int room = c.GetMaterialRoomLeft(key, true);   // what he may take: inside a laborer's search, less the kept share
                if (room <= 0) continue;
                int least = LeastFor(c, key);
                if (least <= 0) continue;
                if (Mathf.Min(room, BestStore(key)) >= least) return true;   // one store must hold the load: a trip goes to one store
            }
            return false;
        }

        // The most of a material that any one store a laborer may fetch from holds now (counted twice a second a material).
        private static readonly System.Collections.Generic.Dictionary<string, int> best = new System.Collections.Generic.Dictionary<string, int>();
        private static readonly System.Collections.Generic.Dictionary<string, float> bestAt = new System.Collections.Generic.Dictionary<string, float>();
        private static int BestStore(string key)
        {
            float at; int most;
            if (bestAt.TryGetValue(key, out at) && Time.unscaledTime - at < 0.5f && best.TryGetValue(key, out most)) return most;
            most = 0;
            var stores = Storage.RetrievableInstances;
            for (int i = 0; i < stores.Count; i++)
            {
                var st = stores[i];
                if (st == null || !st.IsResourceRetrievableAndUnlocked(key)) continue;
                int a = st.GetResourceAvailable(key);
                if (a > most) most = a;
            }
            best[key] = most; bestAt[key] = Time.unscaledTime;
            return most;
        }

        [HarmonyPatch(typeof(CanFindConstruction), "AreResourcesAvailable"), HarmonyPostfix]
        private static void SiteTest(Constructable construction, ref bool __result)
        {
            if (!__result || construction == null) return;
            try { if (!Enough(construction)) { __result = false; Say(construction); } }
            catch (Exception ex) { if (said++ < 12) Plugin.Log.LogWarning("[loads] the site test: " + ex.Message); }
        }

        [HarmonyPatch(typeof(IsAnyPriorityConstructionAvailable), "AreResourcesAvailable"), HarmonyPostfix]
        private static void PrioritySiteTest(Constructable construction, ref bool __result)
        {
            if (!__result || construction == null) return;
            try { if (!Enough(construction)) __result = false; }
            catch (Exception ex) { if (said++ < 12) Plugin.Log.LogWarning("[loads] the priority site test: " + ex.Message); }
        }

        private static void Say(Constructable c)
        {
            if (said >= 1) return;   // once a session (it was six, all six spent in a minute of log a3d8a3ac; seen working since November)
            said++;
            string name = c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.name : c.name;
            if (Plugin.Details.Value) Plugin.Log.LogInfo($"[loads] {name} is passed over for now: of what it lacks there is something in the kingdom, but no one store holds a load of {Least} (or of all it still needs, if less). The game would have sent a laborer for a single unit.");
        }

        // A laborer's load of a material: the game's own sum (ResourceData.GetCarryCapacity: the weight's base, the
        // profession's share, the hero's presence). Until 2026-12-04 it was also cut to the size of his own hands-store
        // (worker.storage), which the game uses only to size its search for a store (CanFindMaterialSource.FindStorage)
        // and never at the pick-up (GetResourceToPickup): Jess, with a hero of level 19, saw laborers take 5 iron for a
        // site lacking 75 where a blacksmith fetched 15. Proven in log 5d1e18e2: the hands-store is sized 5 for every good, and
        // with the cut gone a hut's laborer took 15 iron and 29 wool, a guild's 29 and 58 (hero level 19).
        private static int Carry(Worker w, string key)
        {
            try
            {
                var rd = DataManager.Instance.GetResourceDataFromKey(key);
                int b = rd != null ? rd.GetCarryCapacity(w.GetProfessionData()) : 0;
                if (b > 0) return b;
            }
            catch { }
            int a = Hands(w, key);
            return a > 0 ? a : int.MaxValue;
        }
        private static int Hands(Worker w, string key) { try { return w.storage != null ? w.storage.GetResourceCapacityAmount(key) : 0; } catch { return 0; } }

        private static Storage Nearest(Worker w, string key, int amount)
        {
            Storage best = null; float bestD = float.PositiveInfinity;
            var stores = Storage.RetrievableInstances;
            Vector3 from = w.transform.position;
            for (int i = 0; i < stores.Count; i++)
            {
                var st = stores[i];
                if (st == null || !st.HasAmountStored(key, amount) || !st.IsResourceRetrievableAndUnlocked(key)) continue;
                float d = (st.transform.position - from).sqrMagnitude;
                if (d < bestD) { bestD = d; best = st; }
            }
            return best;
        }

        // The store: for the first material of the site that can be fetched, the nearest store with a full load, else the
        // nearest with the smallest load. A fault here hands the choice back to the game's own method.
        [HarmonyPatch(typeof(CanFindMaterialSource), "FindStorage"), HarmonyPrefix]
        private static bool FindStore(Worker ___worker, Constructable ___constructable, ref Transform __result)
        {
            try
            {
                var c = ___constructable; var w = ___worker;
                var mats = c != null && c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.material : null;
                if (w == null || mats == null) return true;
                __result = null;
                for (int i = 0; i < mats.Count; i++)
                {
                    if (mats[i] == null || mats[i].resourceData == null) continue;
                    string key = mats[i].resourceData.key;
                    int room = c.GetMaterialRoomLeft(key, true);
                    if (room <= 0) continue;
                    int least = LeastFor(c, key);
                    if (least <= 0) continue;
                    int cap = Carry(w, key);
                    int full = Mathf.Min(room, cap);
                    if (least > cap) least = cap;
                    if (full < least || full <= 0) continue;   // his share of it (the kept materials) does not reach a load
                    var best = Nearest(w, key, full);
                    if (best == null && least < full) best = Nearest(w, key, least);
                    if (best != null) { __result = best.transform; return false; }
                }
                return false;
            }
            catch (Exception ex)
            {
                if (said++ < 12) Plugin.Log.LogWarning("[loads] the choice of store: " + ex.Message);
                return true;
            }
        }

        // What is picked up at the store chosen: the first material of the site of which it gives at least the smallest load.
        [HarmonyPatch(typeof(CanFindMaterialSource), "GetResourceToPickup"), HarmonyPrefix]
        private static bool WhatToPickUp(Storage pickupStorage, Worker ___worker, Constructable ___constructable, ref KeyValue<string, int> __result)
        {
            try
            {
                var c = ___constructable; var w = ___worker;
                var mats = c != null && c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.material : null;
                if (w == null || mats == null || pickupStorage == null) return true;
                for (int i = 0; i < mats.Count; i++)
                {
                    if (mats[i] == null || mats[i].resourceData == null) continue;
                    string key = mats[i].resourceData.key;
                    int room = c.GetMaterialRoomLeft(key, true);
                    if (room <= 0) continue;
                    int least = LeastFor(c, key);
                    if (least <= 0) continue;
                    int cap = Carry(w, key);
                    if (least > cap) least = cap;
                    int num = Mathf.Min(Mathf.Min(room, pickupStorage.GetResourceAvailable(key)), cap);
                    if (num < least || num <= 0 || !pickupStorage.HasAmountStored(key, num)) continue;
                    __result = new KeyValue<string, int>(key, num);
                    return false;
                }
                return true;   // nothing of a load here by our count: the game's own answer stands rather than none
            }
            catch (Exception ex)
            {
                if (said++ < 12) Plugin.Log.LogWarning("[loads] what is picked up: " + ex.Message);
                return true;
            }
        }
    }
}
