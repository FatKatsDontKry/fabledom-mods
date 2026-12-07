using System;
using System.Linq;
using HarmonyLib;
using Nielsen;

namespace FabledomFixes
{
    // The top bar shows a resource's whole stock, while the game's own checks (a mission's, a letter's, a quest's goods; a
    // building's cost) ask what is free of it: the stock less what is promised to workers on their way to fetch it
    // (SaveableResourceAmountData.reserved). So "needs 10 coal" stood beside 12 in the bar with nothing to say why (the author,
    // 2026-11-27: "it says I need 10 coal, but the rss bar says I have 12... It's never quite in agreement with the quest
    // counting", "This is a base game problem too"). The bar's tooltip for a resource now says how much of it is promised
    // and how much is free, after the game's own lines, its line on stock held where it cannot be fetched
    // (GLOBAL_RESOURCE_UNAVAILABLE, stock the bar does not count) included. The number in the bar is left as the game shows it.
    internal static class PromisedTooltip
    {
        private static bool warned;

        [HarmonyPatch(typeof(ResourceUiSlot), "GetGlobalInfoString"), HarmonyPostfix]
        private static void Promised(ResourceData resourceData, ref string __result)
        {
            try
            {
                if (resourceData == null || DataManager.Instance == null || DataManager.Instance.gameData == null) return;
                var g = DataManager.Instance.gameData.globalResources.FirstOrDefault(x => x != null && x.key == resourceData.key);
                if (g == null || g.reserved <= 0) return;
                int promised = Math.Min(g.reserved, g.amount), free = Math.Max(0, g.amount - g.reserved);
                __result = (__result ?? "") + $"\n\n{promised} reserved for workers; {free} free";   // 2026-11-27: "simplify the line to \"3 reserved for workers; 9 free\""
            }
            catch (Exception ex) { if (!warned) { warned = true; Plugin.Log.LogWarning("[promised] the top bar's tooltip: " + ex.Message); } }
        }
    }
}
