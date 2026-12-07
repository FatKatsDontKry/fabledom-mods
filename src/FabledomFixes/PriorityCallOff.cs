using System;
using System.Linq;
using BehaviorDesigner.Runtime.Tasks;
using HarmonyLib;
using Nielsen;

namespace FabledomFixes
{
    // A laborer called off for priority in the middle of a trip took his load to the wrong site (the base game; a test game's
    // log d80e9c36, 2026-11-23). The Farm was unticked while a guild laborer was fetching 8 wood for it; the task
    // IsAnyPriorityConstructionAvailable answers Success for a laborer whose own site is unticked the moment a ticked one
    // can be worked, he took a spot at the Puppet show with the wood still promised to him, fetched it and carried it
    // there: "Tried to add material: wood 8 to Puppet show(Clone). But resource not found", three times over, the load
    // returned or lost, and the Farm left counting 8 wood as on its way until the game's "Had to force empty material
    // transit".
    //
    // The mend, as it was put: "in hand finishes and reserved clears".
    //  - With a load in his hands he is not called off: the answer is Failure until he has delivered it.
    //  - With a load only promised to him (reserved at a store, not picked up), he is called off and the promise is let
    //    go cleanly: the store's reserve is cleared, and the amount is taken off the old site's count of what is on its
    //    way, so the next laborer fetches it. Only a material of the site he leaves is let go; his meal is his own.
    [HarmonyPatch]
    internal static class PriorityCallOff
    {
        private static int heldLogs, clearedLogs;

        [HarmonyPatch(typeof(IsAnyPriorityConstructionAvailable), nameof(IsAnyPriorityConstructionAvailable.OnUpdate)), HarmonyPostfix]
        private static void CalledOffCleanly(IsAnyPriorityConstructionAvailable __instance, Constructable ____construction, ref TaskStatus __result)
        {
            try
            {
                if (__result != TaskStatus.Success || __instance == null || __instance.Owner == null) return;
                var w = __instance.Owner.GetComponent<Worker>();
                if (w == null) return;
                var site = ____construction;

                if (w.storage != null && !w.storage.IsEmpty())
                {
                    __result = TaskStatus.Failure;
                    if (heldLogs++ < 6)
                    {
                        var first = w.storage.GetFirstStoredResource();
                        if (Plugin.Details.Value) Plugin.Log.LogInfo($"[priority] {Who(w)} is wanted at a prioritised site and has {(first != null ? first.amount + " " + first.key : "a load")} in hand for {SiteName(site)}: he delivers it first.");
                    }
                    return;
                }

                if (site == null || w.resourceReservations == null || w.resourceReservations.Count == 0) return;
                for (int i = w.resourceReservations.Count - 1; i >= 0; i--)
                {
                    var r = w.resourceReservations[i];
                    if (r == null || string.IsNullOrEmpty(r.key)) continue;
                    if (site.materialsInTransit == null || !site.materialsInTransit.Any(x => x != null && x.key == r.key)) continue;   // not a material of this site: his own errand
                    bool gone = false;
                    try { gone = r.storage == null || r.storage.gridObject == null || r.storage.gridObject.destroyable == null || r.storage.gridObject.destroyable.isBeingDestroyed; } catch { gone = true; }
                    if (!gone) r.storage.ClearReserve(r.key, r.amount, r.alterGlobal);
                    site.RemoveMaterialsInTransit(r.key, r.amount);
                    w.resourceReservations.RemoveAt(i);
                    if (clearedLogs++ < 6)
                        if (Plugin.Details.Value) Plugin.Log.LogInfo($"[priority] {Who(w)} is called off {SiteName(site)} to a prioritised site with {r.amount} {r.key} promised to him and not yet picked up: the promise is let go and taken off {SiteName(site)}'s count of what is on its way.");
                }
            }
            catch (Exception ex) { if (heldLogs++ < 8) Plugin.Log.LogWarning("[priority] a clean call-off: " + ex.Message); }
        }

        // The same family, by another door (log f9763e7b: "Ran into issue 2 reseting material in transit: ..., Farm(Clone),
        // Sawmill(Clone), plank, 3"). ResetTransitMaterialOnEnd, which takes an unfinished trip's load off the site's count
        // of what is on its way, remembers the site as it was when the round began (OnStart), and the call-off comes after
        // that, at the round's head. A laborer called off the Farm to the Cafe, who then promises himself 3 plank for the
        // Cafe and is cut short on the way (hunger, a break: the worker tree above re-asks its conditions), had the 3 plank
        // taken off the Farm, which has no plank on its list, and left on the Cafe's count until the game's "Had to force
        // empty material transit". Before the decorator does its sum, the site is the one the tree holds now.
        private static int siteLogs;
        [HarmonyPatch(typeof(ResetTransitMaterialOnEnd), nameof(ResetTransitMaterialOnEnd.Decorate)), HarmonyPrefix]
        private static void TheSiteOfNow(ResetTransitMaterialOnEnd __instance, ref Constructable ___constructable, Worker ___worker)
        {
            try
            {
                var go = __instance != null && __instance.construction != null ? __instance.construction.Value : null;
                var now = go != null ? go.GetComponent<Constructable>() : null;
                if (now == null || now == ___constructable) return;
                // Said only when there is a load to take off a count: a round with a call-off in it that ran to its end comes
                // here too, with empty hands and nothing promised, and the first wording called every one of those "a trip
                // cut short" (log 62b1be7f, four lines, none of them shown to be one).
                bool load = false;
                try { load = ___worker != null && ((___worker.storage != null && !___worker.storage.IsEmpty()) || ___worker.HasResourceReservation()); } catch { }
                if (load && siteLogs++ < 4) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[priority] a trip cut short after a call-off, with a load in hand or promised: it is taken off {SiteName(now)}'s count of what is on its way, not {SiteName(___constructable)}'s (the site the round began with).");
                ___constructable = now;
            }
            catch { }
        }

        private static string Who(Worker w)
        {
            try { return w.unit != null ? w.unit.GetLocalizedBirthName() : w.name; } catch { return "a laborer"; }
        }

        private static string SiteName(Constructable c)
        {
            if (c == null) return "his site";
            return c.worldObject != null && c.worldObject.data != null ? c.worldObject.data.name : c.name;
        }
    }
}
