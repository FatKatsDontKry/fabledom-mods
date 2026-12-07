using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace FabledomPerformance
{
    // A rest while the game stands paused and untouched (Jess, 2026-12-05: "Fable dom keeps my computer cranking even when
    // it' paused, especially late game. It never stops."). Pausing stops the game's clock, not its drawing: Unity draws the
    // whole kingdom again at every frame as fast as it can, and with a late kingdom on the screen a paused frame costs as much
    // as it ever does (36 to 50 ms at 2,200 fablings, October's profiles), so the machine is never idle.
    // While the clock stands at 0 and no key, button, wheel or mouse movement has come for AfterSeconds (or the window is not
    // in front), the frame rate is capped at FramesPerSecond; the first input lifts the cap in the same frame. The cap is the
    // engine's own (vSync off and Application.targetFrameRate, both put back as they were), so everything waits together and
    // nothing of the game is skipped. Never while a save is loading, in a cutscene, with the interface hidden, or while one of
    // the game's films plays (the wedding's, a teaching video: both stop the clock and want no input). The file is read again
    // each time the clock stops, so an edit takes hold at the next pause.
    internal static class PausedRest
    {
        internal static ConfigEntry<bool> Enabled; internal static ConfigEntry<int> Fps; internal static ConfigEntry<float> AfterSeconds;
        private static ConfigFile file;
        private static bool resting, wasPaused; private static int vSyncWas, targetWas, rests, said, framesAtBegin;
        private static float lastInput, began, restedSeconds; private static Vector3 mouseWas;
        private static System.Reflection.FieldInfo bigVideo, smallVideo; private static bool videoFieldsAsked;

        internal static void Bind(ConfigFile config)
        {
            file = config;
            Enabled = config.Bind("Rest while paused", "Enabled", true,
                "While the game is paused and nothing has been pressed or moved for AfterSeconds (or its window is not in front), draw at FramesPerSecond instead of flat out, so the computer rests. The first key or mouse movement lifts it.");
            Fps = config.Bind("Rest while paused", "FramesPerSecond", 10, "Frames a second while resting (1 to 60).");
            AfterSeconds = config.Bind("Rest while paused", "AfterSeconds", 5f, "Seconds paused with no key, button, wheel or mouse movement before the rest begins.");
        }

        // Every frame, from the plugin's Update.
        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            bool focused = Application.isFocused;
            Vector3 mouse = UnityEngine.Input.mousePosition;
            if (focused && (UnityEngine.Input.anyKey || UnityEngine.Input.mouseScrollDelta.y != 0f || (mouse - mouseWas).sqrMagnitude > 1f)) lastInput = now;
            mouseWas = mouse;

            bool paused = Time.timeScale <= 0f;
            if (paused && !wasPaused) { try { file.Reload(); } catch { } lastInput = now; }   // the clock stopping counts as a touch: a letter that opens by itself is not dimmed at once
            wasPaused = paused;

            bool want = paused && Enabled.Value && (!focused || now - lastInput >= Mathf.Max(0f, AfterSeconds.Value)) && MayRest();
            if (want && !resting) Begin(now, focused);
            else if (!want && resting) End(now);
        }

        private static bool MayRest()
        {
            var gm = GameManager.Instance; var dm = DataManager.Instance;
            if (gm == null || dm == null || !dm.isLoadComplete) return false;
            var main = gm.GetMainState();
            if (main != MainState.PLAYING && main != MainState.PAUSE) return false;
            var sub = gm.GetSubState();
            if (sub == SubState.MODAL_HIDE_UI || sub == SubState.RECORDING || sub == SubState.FOLLOWING || sub == SubState.SCREENSHOT) return false;
            var ui = UIManager.Instance;
            if (ui != null)
            {
                if (ui.isWeddingVideoPlaying) return false;
                var video = ui.videoPlayerContainer;
                if (video != null)
                {
                    if (!videoFieldsAsked) { videoFieldsAsked = true; bigVideo = AccessTools.Field(typeof(TeachingVideoPlayerContainer), "uiPanel"); smallVideo = AccessTools.Field(typeof(TeachingVideoPlayerContainer), "ingameVideoPanel"); }
                    var big = bigVideo != null ? bigVideo.GetValue(video) as GameObject : null; var small = smallVideo != null ? smallVideo.GetValue(video) as GameObject : null;
                    if ((big != null && big.activeInHierarchy) || (small != null && small.activeInHierarchy)) return false;
                }
            }
            return true;
        }

        private static void Begin(float now, bool focused)
        {
            vSyncWas = QualitySettings.vSyncCount; targetWas = Application.targetFrameRate;
            int fps = Mathf.Clamp(Fps.Value, 1, 60);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = fps;
            resting = true; began = now; rests++; framesAtBegin = Time.frameCount;
            if (said < 2) if (Plugin.Details.Value) Plugin.Log.LogInfo($"Rest while paused: the game stands paused and {(focused ? $"untouched for {AfterSeconds.Value:0.#} s" : "its window is not in front")}; drawing at {fps} frames a second until a key or the mouse moves (it was vSync {vSyncWas}, frame cap {(targetWas <= 0 ? "none" : targetWas.ToString())}).");
        }

        private static void End(float now)
        {
            QualitySettings.vSyncCount = vSyncWas; Application.targetFrameRate = targetWas;
            resting = false; restedSeconds += now - began;
            // the frames drawn while it lasted say whether the cap held (Jess, 2026-12-07: "Is our pause, reduce system tume
            // performance fix working?": the lines showed it begin and end, not what was drawn between)
            int frames = Time.frameCount - framesAtBegin; float lasted = Mathf.Max(0.01f, now - began);
            if (said++ < 2) if (Plugin.Details.Value) Plugin.Log.LogInfo($"Rest while paused: over after {now - began:0} s ({(Time.timeScale > 0f ? "the clock runs again" : "a key or the mouse")}): {frames} frame(s) drawn in that time, {frames / lasted:0.#} a second; drawing flat out again.");
        }

        internal static void AtQuit()
        {
            if (resting) End(Time.realtimeSinceStartup);
            if (rests > 0) if (Plugin.Details.Value) Plugin.Log.LogInfo($"Rest while paused: {rests} rest(s) this session, {restedSeconds / 60f:0.#} minutes in all.");
        }
    }
}
