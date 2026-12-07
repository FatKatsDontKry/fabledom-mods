using System;
using System.Collections.Generic;
using HarmonyLib;
using Nielsen;

namespace FabledomFixes
{
    // A letter that asks for a building waits until the building stands finished (Jess, 2026-12-07: "I just got feeling
    // adventurous before my embassy was done.... Is that right?", then "build").
    //
    // The game's test for a letter that needs so many of a building (WorldEventData.hasMinStructure, minStructure,
    // minStructureAmount; some three dozen of its letters, among them Feeling adventurous with its Embassy, Fresh bread,
    // Iron magic, Curious soldiers) counts every one that is placed: Placeable.Instances with that data's id, with no look
    // at whether it is built. So a building site is enough, and a letter whose quest needs the building at work (three
    // missions in 90 days, or 10 nobility lost) comes while it is still scaffolding.
    //
    // Here the count is of the finished ones. A thing the game gives no building site (no Constructable) counts as it
    // stands. A letter with a set date that finds its building unfinished on its day waits for that day to come round
    // again, as it would with no building at all; a letter of the daily draw may come any day after the last nail.
    // Nothing else of the test is touched: its other conditions, and the limit on how many of a building there may be,
    // are the game's.
    [HarmonyPatch]
    internal static class LettersWaitForBuildings
    {
        private static readonly HashSet<string> said = new HashSet<string>();
        private static int faults;

        [HarmonyPatch(typeof(WorldEventManager), "IsEventUnavailable", new[] { typeof(List<SaveableWorldEventData>), typeof(WorldEventData) }), HarmonyPostfix]
        private static void FinishedOnes(WorldEventData eventToCheck, ref bool __result)
        {
            if (__result || eventToCheck == null || !eventToCheck.hasMinStructure || eventToCheck.minStructure == null) return;
            try
            {
                var wanted = eventToCheck.minStructure;
                int placed = 0, finished = 0;
                var all = Placeable.Instances;
                for (int i = 0; i < all.Count; i++)
                {
                    var p = all[i];
                    if (p == null || p.worldObject == null || p.worldObject.data == null || p.worldObject.data.id != wanted.id) continue;
                    placed++;
                    var c = p.worldObject.GetComponent<Constructable>();
                    if (c == null || c.isConstructionComplete) finished++;
                }
                if (finished >= eventToCheck.minStructureAmount) return;
                __result = true;
                // once a letter a session: the game passed it on the placed ones and it is held for the unfinished
                if (said.Add(eventToCheck.key ?? ""))
                    if (Plugin.Details.Value) Plugin.Log.LogInfo($"[letters wait] '{eventToCheck.key}' asks for {eventToCheck.minStructureAmount} {wanted.name}: {placed} placed, {finished} finished. The game would send it on the placed ones; it waits for the finished.");
            }
            catch (Exception ex) { if (faults++ < 3) Plugin.Log.LogWarning("[letters wait] " + ex.Message); }
        }
    }
}
