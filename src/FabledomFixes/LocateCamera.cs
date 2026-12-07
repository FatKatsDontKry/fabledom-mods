using System;
using HarmonyLib;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // A locate to anything up on a hill lifted the camera and dropped it (Jess, 2026-11-30: "it does a weird back up and
    // fall down thing when you locate to something on the higher plane, up on the hills"). The game's own fault: the
    // camera's holder is kept on the ground plane, CameraController.HandleInput writing its height to 0 every frame, but
    // ForcePositionTransition (every locate: a notice's button, the overview's "Go to", a troll camp's, the hero's
    // inspecting) flies the holder to the thing's own position, height and all, with the input held off for the second
    // the flight takes. A thing on a hill stands 20 up, so the holder climbs 20 on the way, which reads as the view
    // backing off, and the first frame after the flight puts it at 0 again at a stroke, the fall. The flight is given the
    // height the holder already has, so it ends where a pan by hand would.
    internal static class LocateCamera
    {
        private static int logs;

        [HarmonyPatch(typeof(CameraController), nameof(CameraController.ForcePositionTransition)), HarmonyPrefix]
        private static void KeepTheHoldersHeight(CameraController __instance, ref Vector3 position)
        {
            try
            {
                float own = __instance.transform.position.y;
                if (Mathf.Abs(position.y - own) < 0.01f) return;
                if (logs++ < 1) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[locate] the camera is sent to a place {position.y:0.#} high ({position.x:0}, {position.z:0}); its holder stays at its own height of {own:0.#}, as the game keeps it between locates.");
                position.y = own;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[locate] " + ex.Message); }
        }
    }
}
