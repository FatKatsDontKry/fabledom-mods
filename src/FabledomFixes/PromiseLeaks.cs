using System;
using HarmonyLib;
using Nielsen;

namespace FabledomFixes
{
    // A worker who sits down to eat lets go every promise a store has made him, and the game does it without telling the
    // kingdom's count (Eat.OnUpdate: Worker.ClearResourceReservations(alterGlobal: false)). That is right for the meal
    // promised at his own home's shelf, which the count never knew of. It is wrong for a promise the count WAS told of
    // (a fetch from a store that gives goods out: the count went down by the whole load the moment it was promised): a
    // worker who breaks off such a fetch to eat leaves the load lying free in the store and missing from the count, for
    // good. Seen by the ledger, log cd560084 (2026-12-01): "coal ... 5 in all: promised at Stockpile lot - boxes, which
    // gives it out (the count told)" and "5 in all: a promise ended at Stockpile lot - boxes ... (the count not told),
    // called by Storage.ClearReserve < Worker.ClearResourceReservations < Eat.OnUpdate"; with a spy job's 20 the coal's
    // gap of 25. Jess, 2026-11-30: "there are 20 sitting in a scriptorium that no one can access. It's not just a HUD bug".
    //
    // The mend: just before the game's own step, the count is given back what it was told of and will not get back: the
    // whole of a promise of goods that are not food, and all but the one unit eaten of a promise of food (the game eats
    // one from the promised store and tells the count of none of it; read in the code, not yet seen in a log).
    [HarmonyPatch]
    internal static class PromiseLeaks
    {
        private static int logs, faults;

        [HarmonyPatch(typeof(Eat), nameof(Eat.OnUpdate)), HarmonyPrefix]
        private static void BeforeEating(Worker ___worker)
        {
            try
            {
                var w = ___worker;
                if (w == null || w.resident == null || !w.resident.HasHousing()) return;   // the game's step does nothing for the homeless
                if (w.resourceReservations == null || w.resourceReservations.Count == 0 || DataManager.Instance == null) return;
                foreach (var r in w.resourceReservations)
                {
                    if (r == null || !r.alterGlobal || r.amount <= 0 || string.IsNullOrEmpty(r.key)) continue;
                    var rd = DataManager.Instance.GetResourceDataFromKey(r.key);
                    bool food = rd != null && rd.resourceGroup == ResourceGroup.FOOD;
                    int back = r.amount - (food ? 1 : 0);
                    if (back <= 0) continue;
                    Utils_Resources.AddMaterialToGlobalStorage(r.key, back, false);
                    if (logs++ < 6) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[promised] a worker sits down to eat with {r.amount} {r.key} still promised to him at a store: {back} given back to the kingdom's count, which the game would have left out of it for good{(food ? " (the one he eats is the game's to take)" : "")}.");
                }
            }
            catch (Exception ex) { if (faults++ < 3) Plugin.Log.LogWarning("[promised] before eating: " + ex.Message); }
        }
    }
}
