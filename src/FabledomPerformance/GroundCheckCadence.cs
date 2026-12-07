using System;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace FabledomPerformance
{
    // Every walker with gravity casts a ray to the ground on every physics step (AIBase.RaycastPosition) and snaps to
    // the hit. With ~1,400 awake walkers and 5 physics steps a frame that is ~7,000 raycasts a frame, most of the
    // 36-46 ms "walker movement" cost. Turning gravity off (the old GroundCheck = Off) removed the raycast but also
    // the only thing that ever updates a walker's height, so on a slope it walked into the hill.
    //
    // This keeps the ray but casts it every GroundCheckEverySteps physics steps per walker, staggered so the casts
    // spread evenly across steps; on the steps between, the walker stands on the last ground height it found.
    //
    // The game's own ray only reaches as far below the feet as gravity has pulled the walker since the last step, so
    // a walker going downhill is found by gravity building up step by step. Holding the height between casts stops
    // that, and the first version never came back down a hill (Jess, 2026-10-12). So the cast made here probes a
    // few units below the feet as well, and a descending walker is put on the ground every cast.
    //
    // 2026-11-30, the falls. Walkers have been going through the ground since the cadence was set to 4 in Jess's game:
    // in every long log, mid-walk (a woodcutter with his load, messengers, the idle), thickest round the hill by the
    // Embassy, caught at -20 by Fixes' patrol or at the map's origin a hundred under their square. Three things in the
    // steps between casts did it together: the height was carried along the last slope by the DISTANCE from the last
    // hit, whichever way the walker then went (down a slope and back up it, he was carried further down); a pair of
    // hits either side of a hill's edge gave the steepest slope allowed, 2 in 1; and a cast begun under the surface
    // meets no ground, after which the game's own ray, begun at the walker's feet, never does either and its gravity
    // takes him. Now the carry is signed by the way he goes, a step between two hits (an edge) carries no slope, the
    // carry is kept within the cast's own reach above his feet, and a cast that meets nothing is made once more from
    // high above before the walker is given up to gravity.
    [HarmonyPatch]
    internal static class GroundCheckCadence
    {
        internal static ConfigEntry<int> EverySteps;
        internal static ConfigEntry<float> ProbeBelow;

        // Between casts the height follows the slope of the last two ground hits (Jess, 2026-10-12: holding the height
        // between casts looked jerky on hills).
        private class State { public int Step; public bool HasHit; public Vector3 Hit, PrevHit; public bool HasPrev; public float Slope, DirX, DirZ; }
        private static int sunkLogs;
        private static readonly ConditionalWeakTable<AIBase, State> States = new ConditionalWeakTable<AIBase, State>();
        private static readonly AccessTools.FieldRef<AIBase, float> VerticalVelocity = AccessTools.FieldRefAccess<AIBase, float>("verticalVelocity");
        private static readonly AccessTools.FieldRef<AIBase, float> LastDeltaTime = AccessTools.FieldRefAccess<AIBase, float>("lastDeltaTime");
        private static readonly AccessTools.FieldRef<AIBase, RaycastHit> LastHit = AccessTools.FieldRefAccess<AIBase, RaycastHit>("lastRaycastHit");
        private static readonly RaycastHit[] Hits = new RaycastHit[8];
        private static int serial;

        internal static void Bind(ConfigFile config)
        {
            EverySteps = config.Bind("Walkers", "GroundCheckEverySteps", 1,
                "Cast the ground ray every N physics steps per walker instead of every step (1 = the game's behaviour). Between casts a walker " +
                "stands on the last ground height it found. 4 removes three quarters of the raycasts; walkers on slopes get a new height every 0.08 s.");
            ProbeBelow = config.Bind("Walkers", "GroundProbeBelow", 3f,
                "How far below the feet the cast looks for ground (units), so a walker going downhill is found. The game's own ray only reaches as far as gravity pulled since the last step.");
        }

        [HarmonyPatch(typeof(AIBase), "RaycastPosition"), HarmonyPrefix]
        private static bool Before(AIBase __instance, Vector3 position, float lastElevation, ref Vector3 __result)
        {
            int every = EverySteps.Value;
            if (every <= 1 || WalkerGroundCheck.IsOff) return true;
            if (!States.TryGetValue(__instance, out var s))
            {
                s = new State { Step = serial++ % every };   // stagger: not every walker casts on the same step
                States.Add(__instance, s);
            }
            s.Step++;
            if (s.Step < every && s.HasHit)
            {
                // Between casts: the last ground height, carried along the slope of the last two hits; "grounded",
                // so gravity does not build up.
                // The way gone since the last hit, measured along the way the slope was read: back the way he came
                // counts against it. And never further from the last ground than the next cast can see past: it begins
                // (half his height and a quarter) above his feet, so a carry kept under that leaves the surface in its way.
                float dx = position.x - s.Hit.x, dz = position.z - s.Hit.z;
                float along = dx * s.DirX + dz * s.DirZ;
                var body = __instance.transform;
                float reach = Mathf.Max(0.2f, body.localScale.y * __instance.height * 0.5f);
                float carry = Mathf.Clamp(s.Slope * along, -reach, reach);
                __result = new Vector3(position.x, s.Hit.y + carry, position.z);
                VerticalVelocity(__instance) = 0f;
                return false;
            }
            s.Step = 0;

            // The cast: from above the head down to ProbeBelow under the feet (plus any drop since the last step).
            var tr = __instance.transform;
            float half = tr.localScale.y * __instance.height * 0.5f;
            float up = half + 0.25f;
            float length = up + Mathf.Max(0f, ProbeBelow.Value) + Mathf.Max(0f, lastElevation - position.y);
            int n = Physics.RaycastNonAlloc(position + Vector3.up * up, Vector3.down, Hits, length, __instance.groundMask, QueryTriggerInteraction.Ignore);
            int best = -1;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.transform == null || h.transform == tr || h.transform.IsChildOf(tr)) continue;   // not our own body
                if (best < 0 || h.distance < Hits[best].distance) best = i;
            }
            if (best >= 0)
            {
                var hit = Hits[best];
                LastHit(__instance) = hit;
                VerticalVelocity(__instance) *= Math.Max(0f, 1f - 5f * LastDeltaTime(__instance));
                if (s.HasHit) { s.PrevHit = s.Hit; s.HasPrev = true; }
                s.Hit = hit.point; s.HasHit = true;
                // slope along the ground between the last two hits: rise over run, signed by the direction of travel
                s.Slope = 0f; s.DirX = 0f; s.DirZ = 0f;
                if (s.HasPrev)
                {
                    float rx = s.Hit.x - s.PrevHit.x, rz = s.Hit.z - s.PrevHit.z;
                    float run = Mathf.Sqrt(rx * rx + rz * rz);
                    float rise = s.Hit.y - s.PrevHit.y;
                    // a slope only where the ground rises no faster than it runs: more is an edge (a hill's side, a
                    // step), and nothing is carried over an edge
                    if (run > 0.05f && Mathf.Abs(rise) <= run) { s.Slope = rise / run; s.DirX = rx / run; s.DirZ = rz / run; }
                }
                __result = hit.point;
            }
            else
            {
                // Nothing within reach. Before he is given up to gravity, once more from high above: a walker who has
                // sunk under the surface (a carry gone wrong, a setting-down under the ground) has it over his head,
                // where neither this cast nor the game's own, begun at his feet, can meet it.
                int m = Physics.RaycastNonAlloc(position + Vector3.up * 40f, Vector3.down, Hits, 40f + Mathf.Max(0f, ProbeBelow.Value), __instance.groundMask, QueryTriggerInteraction.Ignore);
                int over = -1;
                for (int i = 0; i < m; i++)
                {
                    var h = Hits[i];
                    if (h.transform == null || h.transform == tr || h.transform.IsChildOf(tr)) continue;
                    if (over < 0 || h.distance > Hits[over].distance) over = i;   // the lowest ground over him: the nearest to where he is
                }
                if (over >= 0)
                {
                    var hit = Hits[over];
                    if (sunkLogs++ < 6) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[walkers] {__instance.name.Replace("(Clone)", "").Trim()} at ({position.x:0}, {position.z:0}) was {hit.point.y - position.y:0.#} under the ground with nothing under him in reach; set back on it (the ground ray every {every} steps).");
                    LastHit(__instance) = hit;
                    VerticalVelocity(__instance) = 0f;
                    s.Hit = hit.point; s.HasHit = true; s.HasPrev = false; s.Slope = 0f; s.DirX = 0f; s.DirZ = 0f;
                    __result = hit.point;
                }
                else
                {
                    s.HasHit = false;           // no ground at all here: let the game's own gravity act until there is
                    __result = position;
                }
            }
            return false;
        }
    }
}
