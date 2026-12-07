using System;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // Moving a house could not be finished (Jess, 2026-11-11: "now I can't relocate a mage tower...."). The placement
    // tooltip of a house (anything with ShowDesirabilityOverlay: housing and housing hubs, the Barracks among them) lists
    // the desirability the building expects from PlacementManager.latestPlacementData, which only BeginPlacement sets;
    // InitiateRelocation never does. With nothing placed since the load it is null, PlacementTooltip.UpdateSlots throws
    // on every move of the ghost, and the click that would place it is never reached; with something placed it shows
    // that other building's expectations. Before a relocation starts, the data is the moved building's own.
    internal static class RelocateFix
    {
        private static int logs;

        [HarmonyPatch(typeof(PlacementManager), nameof(PlacementManager.InitiateRelocation)), HarmonyPrefix]
        private static void MovedBuildingsData(PlacementManager __instance, GameObject relocationObject)
        {
            try
            {
                var wo = relocationObject != null ? relocationObject.GetComponent<WorldObject>() : null;
                if (wo == null || wo.data == null) return;
                var before = __instance.latestPlacementData;
                __instance.latestPlacementData = wo.data;
                if (logs++ < 3) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[relocate] moving a {wo.data.name}: the placement tooltip reads its own data (was {(before == null ? "none, nothing placed since the load" : before.name)}).");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[relocate] " + ex.Message); }
        }
    }
}
