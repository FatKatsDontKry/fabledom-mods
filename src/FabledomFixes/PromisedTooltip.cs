using System;
using System.Linq;
using HarmonyLib;
using Nielsen;

namespace FabledomFixes
{
    // What the top bar shows and what the game's checks ask (a mission's, a letter's, a quest's goods; a building's cost):
    // in play both are a resource's stock free of what is promised to workers on their way to fetch it, because a
    // promise takes the goods off the kingdom's count the moment it is made (Storage.Reserve -> RemoveMaterialFromGlobal-
    // Storage) and the count's own `reserved` stays 0. A load is the one place that does it another way, and the game
    // never undoes it: GameData.CheckGlobalResources counts the stores again with the promised goods IN the amount and
    // their sum in `reserved`, and nothing in play lowers that `reserved` (a pick-up and a promise let go both leave it
    // alone; the workers' promises themselves are saved and go on after the load). So every promise standing at the save
    // stays in the bar for the whole session: once it is fetched or let go the bar shows that many more than the stores
    // hold. 2026-11-27: "it says I need 10 coal, but the rss bar says I have 12 ... This is a base game problem
    // too"; 2026-12-08, the armament (log 9d07f123: a laborer with 6 promised at the load, fired mid-trip): "it says 6
    // reserved for workers 4 free. But i don't think ther's any reserved for workers?", the stores held 4 ("yeah, the 4
    // was the real count ... the HUD can't be lying"). First built 2026-11-30 for the scrolls and pulled as unproven;
    // the armament proved it.
    //  - PromisedGhost puts the count back the way play keeps it, straight after that recount: the promised goods come
    //    off the amount and `reserved` is 0 (coin and feast supplies are not counted from stores and are left).
    //  - PromisedTooltip's line under a resource in the bar counts the promises in the stores themselves, as they stand
    //    at the hover (the game's own tooltip already walks the stores there, for its line on stock that cannot be fetched).
    [HarmonyPatch]
    internal static class PromisedGhost
    {
        [HarmonyPatch(typeof(GameData), "CheckGlobalResources"), HarmonyPostfix, HarmonyPriority(Priority.Last)]   // last: the ledger, when it is on, reads the recount as the game made it
        private static void AsPlayKeepsIt(GameData __instance)
        {
            try
            {
                if (__instance == null || __instance.globalResources == null) return;
                var said = new System.Collections.Generic.List<string>();
                foreach (var g in __instance.globalResources)
                {
                    if (g == null || g.reserved <= 0 || g.key == "coin" || g.key == "feastSupplies") continue;
                    int was = g.amount, promised = g.reserved;
                    g.amount = Math.Max(0, g.amount - g.reserved); g.reserved = 0;
                    said.Add($"{g.key} {was} -> {g.amount} ({promised} promised)");
                }
                // seen 2026-12-08 (log 6b27d3a5: nine resources, armament 7 -> 1); since then with [Logs] Details only
                if (Plugin.Details.Value) Plugin.Log.LogInfo(said.Count == 0
                    ? "[promised] After the load's recount: no store held a promise; the kingdom's count is as the game made it."
                    : $"[promised] After the load's recount the kingdom's count is free stock again, as in play (the game counts promised goods in after a load and never takes them out): {string.Join(", ", said)}.");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[promised] the load's recount: " + ex.Message); }
        }
    }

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
                if (g == null) return;
                int promised = 0;
                foreach (var st in Storage.AllInstances)
                    if (st != null && st.IsResourceRetrievable(resourceData.key)) promised += st.GetResourceReserved(resourceData.key);
                if (promised <= 0) return;
                int free = Math.Max(0, g.amount - g.reserved);   // what the bar shows: in play the promised goods are off the count already
                __result = (__result ?? "") + $"\n\n{promised} reserved for workers; {free} free";   // 2026-11-27: "simplify the line to \"3 reserved for workers; 9 free\""
            }
            catch (Exception ex) { if (!warned) { warned = true; Plugin.Log.LogWarning("[promised] the top bar's tooltip: " + ex.Message); } }
        }
    }
}
