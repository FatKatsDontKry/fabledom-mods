using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // Construction advances at one flat rate per site while any labourer is hammering (Constructable.Update ->
    // Build(constructionSpeed * dt), gated by a single hasActiveBuilder flag). A second or third builder adds
    // nothing. Jess (2026-10-12): every extra builder should add half of what the previous one added, so two
    // builders build at 1.5x, three at 1.75x, four at 1.875x - more hands help, with diminishing returns.
    //
    // A site takes as many labourers as it has construction spots (one spot, one labourer), so this only shows on
    // buildings with two or more spots. The load-time readout below says how the town's buildings are made.
    [HarmonyPatch]
    internal static class BuildersFix
    {
        // Multiplier for n builders: 1 + s + s^2 + ... (n-1 terms), s = ExtraBuilderShare.
        internal static float Multiplier(int builders)
        {
            float s = Mathf.Clamp(Plugin.ExtraBuilderShare.Value, 0f, 0.99f);
            float m = 1f, term = 1f;
            for (int i = 1; i < builders; i++) { term *= s; m += term; }
            return m;
        }

        // Builders at a site: the labourers holding its construction spots who are currently hammering.
        private static int Builders(Constructable site)
        {
            int n = 0;
            try
            {
                foreach (var w in site.GetAllLaborers())
                    if (w != null && w.isBuilding) n++;
            }
            catch { }
            return n;
        }

        [HarmonyPatch(typeof(Constructable), nameof(Constructable.Build)), HarmonyPrefix]
        private static void MoreHands(Constructable __instance, ref float buildAmount)
        {
            if (__instance == null || __instance.isOneHitBuild || buildAmount <= 0f) return;
            int n = Builders(__instance);
            if (n > 1) buildAmount *= Multiplier(n);
        }

        // (The after-load readout of construction spots and the file mods\diagnostics\construction-spots.md, written at
        // every load since 2026-10-12, were cut on 2026-12-06: the reading is docs/construction-spots-2026-12-06.md.)
    }
}
