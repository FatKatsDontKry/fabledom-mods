using System.Collections;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // The hero raised while his body is still sinking (Jess, 2026-12-02, logs 553a03bb and 9dce533b: "what is going on
    // with my dead hero? the trolls are hitting nothing?"). He lay dead and sinking where he fell; three seconds later he
    // was alive on the same spot, fighting, and unseen.
    //
    // What the game's code says: a body sinks by a coroutine (NonCrowdAnimationController.Sink): five seconds' wait, then
    // it writes the body's place every frame, from the spot it fell, a unit lower a second, until it is `sinkDistance`
    // under; then UnitDeath.AnimateDeath switches the hero's children off and Champion.isSinkComplete is set, which is
    // what offers the Resurrect button at the Hero's quarters. Champion.Revive sets him down at the quarters' door and
    // stops none of that: a hero raised with the sinking still under way would be written back to where he fell on the
    // next frame, switched off at its end, alive, and marked sunk; and the mark is saved.
    //
    // LINES ONLY. A first build of this file (2026-12-02) also ended the sinking at a raising and took the mark off at
    // his fall. Jess had it pulled the same day ("I want to pull the hero rescue? We will leave it out unless the bug is
    // repeatable, but we'll keep the logging"): it happened once, on a raising pressed very quickly, and what the code
    // says above is a reading, not yet seen in a log. Nothing here changes what the game does. The lines say, at his
    // fall, his raising and his sinking's end, what would show that reading right or wrong.
    [HarmonyPatch]
    internal static class HeroRaise
    {
        private static int logs;
        private static float fellAt = -1f;       // the game's clock at his last fall; -1: none since the load
        private static bool sunkSinceFall;        // the sinking's end has been called since that fall
        private static int listeningTo;           // the body whose sinking's end we are told of (an instance id)
        private static void Say(string line) { if (logs++ < 40) if (Plugin.Details.Value) Plugin.Log.LogInfo("[hero] " + line); }
        private static string At(Component c) { var p = c.transform.position; return $"({p.x:0}, {p.z:0}), height {p.y:0.#}"; }
        private static string Shown(Champion c)
        {
            int on = 0, all = 0;
            foreach (Transform t in c.transform) { all++; if (t.gameObject.activeSelf) on++; }
            return $"{on} of {all} of his parts switched on";
        }
        private static bool Dead(Champion c) => c.unit != null && c.unit.health != null && c.unit.health.isDead;

        [HarmonyPatch(typeof(Champion), "HandleDeath"), HarmonyPostfix]
        private static void Falls(Champion __instance)
        {
            try
            {
                var body = __instance.nonCrowdAnimationController;
                if (body != null && body.GetInstanceID() != listeningTo) { listeningTo = body.GetInstanceID(); body.OnSinkComplete += SinkingEnded; }
                Say($"The hero falls at {At(__instance)}; marked sunk {__instance.isSinkComplete}{(__instance.isSinkComplete ? " ALREADY, while alive: the Resurrect button is offered at once, before the body has sunk (the mark was left by a sinking that ended after an earlier raising)" : ": the Resurrect button waits for the body")}.");
                fellAt = Time.time; sunkSinceFall = false;
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[hero] At his fall: " + ex.Message); }
        }

        private static void SinkingEnded()
        {
            try
            {
                var c = Champion.Current;
                sunkSinceFall = true;
                if (c == null) return;
                Say($"The hero's sinking ends at {At(c)}, {(fellAt >= 0f ? $"{Time.time - fellAt:0.#} s after his fall" : "with no fall seen since the load")}; he is {(Dead(c) ? "dead: the button is offered from now" : "ALIVE: raised before it ended, and the game now switches him off (unseen) and marks him sunk")}.");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[hero] At his sinking's end: " + ex.Message); }
        }

        [HarmonyPatch(typeof(Champion), nameof(Champion.Revive)), HarmonyPrefix]
        private static void BeforeRaising(Champion __instance, Vector3 position)
        {
            try
            {
                string body = fellAt < 0f ? "no fall seen since the load (dead in the save)" : sunkSinceFall ? "his body sunk" : $"his body NOT YET SUNK ({Time.time - fellAt:0.#} s after his fall; the sinking goes on and writes his place)";
                Say($"The hero is raised: he lies at {At(__instance)}, {(Dead(__instance) ? "dead" : "NOT dead")}, marked sunk {__instance.isSinkComplete}, {body}; to be set down at ({position.x:0}, {position.z:0}).");
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[hero] Before his raising: " + ex.Message); }
        }

        [HarmonyPatch(typeof(Champion), nameof(Champion.Revive)), HarmonyPostfix]
        private static void Raised(Champion __instance)
        {
            try
            {
                Say($"The hero stands at {At(__instance)} after his raising, {Shown(__instance)}.");
                if (Plugin.Instance != null) Plugin.Instance.StartCoroutine(Later(__instance));
            }
            catch (System.Exception ex) { Plugin.Log.LogWarning("[hero] After his raising: " + ex.Message); }
        }
        private static IEnumerator Later(Champion c)
        {
            foreach (float wait in new[] { 1f, 9f })
            {
                yield return new WaitForSecondsRealtime(wait);
                if (c == null) yield break;
                Say($"The hero {(wait < 2f ? "a second" : "ten seconds")} after his raising: at {At(c)}, {(Dead(c) ? "dead" : "alive")}, {Shown(c)}, marked sunk {c.isSinkComplete}.");
            }
        }
    }
}
