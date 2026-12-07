using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Lowscope.Saving;
using Nielsen;
using UnityEngine;

namespace FabledomFixes
{
    // The autosave writes whatever is on the mouse (the base game; the whole account is docs/game-flows.md, "The
    // autosave, in full"). DataManager.ActivateAutoSave saves every autoSaveInterval seconds of real time whatever the
    // player is doing, and a thing being placed is written as it stands: never set down. Loaded, it is grey where the
    // mouse was, takes its tiles, and nothing finishes or removes it; a chest saved so has lost its goods, a move's
    // ghost is a grey double, and a building limited in number shuts its own build button (Jess's Chancery, 2026-11-23).
    //
    // (1) An autosave that comes due while a thing is on the mouse is held and written the moment the placement ends.
    //     "On the mouse" is PlacementManager.active alone: a single thing (a building, a chest, a move's ghost). The
    //     road and wall tool and the area tool hold nothing (Jess, 2026-11-23: "there's no way that having the road
    //     tool on your mouse messes up a normal autosave"): the area tool has nothing in the world until the mouse is
    //     let go, the line tool one pooled piece and, between its two clicks, the preview; a tool that is up for long
    //     stretches must not keep the autosave away for the sake of one tile, and the list below will show such a
    //     tile if one ever comes out of a save. A hub set down and waiting for its Build button holds nothing either:
    //     the game saves and loads that properly. Placing building after building leaves a gap each time the tool is
    //     put down (PlaceObject ends the placement unless the place-several key is held or the thing repeats by its
    //     data), and a held autosave is written in that gap.
    // (2) After a load, every thing that came out of the save never set down is LISTED. Nothing is removed yet: a log
    //     has to show first that the list holds nothing but such leftovers (Jess, 2026-11-23: "sure, do 1 and 2").
    //     Since 2026-11-24 the road and wall tool's own pieces among them ARE taken away, and what they hid is shown
    //     (below, at the list): the tile the list was to show did come out of a save, and it left holes in his roads.
    internal static class PlacingSaves
    {
        private static bool ours, waiting;

        private static bool Placing(out string what)
        {
            what = null;
            try
            {
                var pm = PlacementManager.Instance;
                if (pm != null && pm.active)
                {
                    string name = null;
                    try { name = pm.placementObject != null && pm.placementObject.wo != null && pm.placementObject.wo.data != null ? pm.placementObject.wo.data.name : null; } catch { }
                    what = name ?? "a thing";
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool InGame()
        {
            // In a game, loaded or new: the main state is playing, paused or a cutscene, and the game is not on its way out
            // (GameplayEnd raises the leaving flag before the menu's scene sets the state).
            try
            {
                var gm = GameManager.Instance;
                if (gm == null || DataManager.Instance == null || PlacementManager.Instance == null) return false;
                if (gm.IsLeavingGameplay()) return false;
                var ms = gm.GetMainState();
                return ms == MainState.PLAYING || ms == MainState.PAUSE || ms == MainState.CUTSCENE;
            }
            catch { return false; }
        }

        [HarmonyPatch(typeof(SaveMaster), nameof(SaveMaster.ExecuteAutosave)), HarmonyPrefix]
        private static bool Hold(int autosaveSlot)
        {
            if (ours) return true;
            string what;
            if (!Placing(out what)) return true;
            try { UIManager.Instance.autoSaveContainer.SetActive(false); } catch { }   // the game showed its badge just before; nothing is being written
            if (waiting) return false;   // one is held already and will be written when the placement ends
            waiting = true;
            if (Plugin.Details.Value) Plugin.Log.LogInfo($"[autosave] due while {what} is on the mouse: held, and written the moment the placement ends (the game would have saved it as it stands, never set down).");
            Plugin.Instance.StartCoroutine(Later(autosaveSlot, what));
            return false;
        }

        private static IEnumerator Later(int slot, string what)
        {
            float began = Time.unscaledTime;
            int clear = 0;
            while (clear < 3)   // three frames in a row with nothing on the mouse (the place-several key puts the next one there in the same frame)
            {
                yield return null;
                if (!InGame())
                {
                    waiting = false;
                    if (Plugin.Details.Value) Plugin.Log.LogInfo("[autosave] the held autosave is dropped: the game was left before the placement ended.");
                    yield break;
                }
                string still;
                clear = Placing(out still) ? 0 : clear + 1;
            }
            bool wrote = false;
            ours = true;
            try
            {
                try { UIManager.Instance.autoSaveContainer.SetActive(true); } catch { }
                SaveMaster.ExecuteAutosave(slot, DataManager.Instance.gameData.realmName);
                wrote = true;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[autosave] writing the held autosave: " + ex.Message); }
            finally { ours = false; waiting = false; }
            if (wrote) if (Plugin.Details.Value) Plugin.Log.LogInfo($"[autosave] the held autosave is written, {Time.unscaledTime - began:0} s after it was due ({what} is off the mouse).");
            yield return new WaitForSecondsRealtime(2f);
            try { UIManager.Instance.autoSaveContainer.SetActive(false); } catch { }
        }

        // (1b) Nothing is hidden in a save (2026-11-24; Jess, log 0a1c3b43 and two pictures of roads with gaps after a
        // load: "a section of road, I know was there ... is missing!"). A piece being placed hides the things under it
        // that may be built over, a road tile among them (Placeable.PlacementMove -> Overwritable.Hide, which switches
        // off the objects that carry the thing's meshes). The road and wall tool is not held back from an autosave (it
        // is up for long stretches), so a save can be written with tiles hidden under its piece or its line, and two
        // things in the save system then go wrong for a tile that is switched off:
        //  - the pool, at the start of every write (ObjectPoolManager.OnBeginWriteToDisk), saves its pieces that are
        //    switched on and WIPES the saved data of those that are off, taking them for idle;
        //  - the table of things to respawn (SaveInstanceManager.OnSave) leaves out a thing switched off before this
        //    frame (SavedInstance.DontSaveInstance) and keeps one switched off in this very frame: the first is gone
        //    from that save, the second comes back with no data at all, at the map's corner, never set down;
        //  - and the placing piece itself saves the names of what it hides (savedHiddenGuids) and hides them again when
        //    it is loaded, for good, being neither placed nor cancelled.
        // The game goes on unharmed (the tiles are shown again when the mouse moves on and saved whole at the next
        // write); only a load of that one save shows the holes. So, before anything is written: whatever a piece that
        // is not yet set down is hiding is shown, and the piece forgets it. The save holds every tile as it stands;
        // the piece hides them again at its next move. A thing set down and waiting for its Build button keeps what it
        // hides: the game means that.
        private static int shownLogs;
        [HarmonyPatch(typeof(ObjectPoolManager), "OnBeginWriteToDisk"), HarmonyPrefix]
        private static void NothingHiddenInASave()
        {
            try
            {
                int shown = 0; string under = null; var names = new List<string>();
                foreach (var p in UnityEngine.Object.FindObjectsOfType<Placeable>())
                {
                    if (p == null || p.hasBeenPlaced || p.overwritableObjects == null || p.overwritableObjects.Count == 0) continue;
                    if (under == null) { under = p.name; try { var w = p.GetComponent<WorldObject>(); if (w != null && w.data != null) under = w.data.name; } catch { } }
                    foreach (var o in p.overwritableObjects)
                    {
                        if (o == null) continue;
                        try
                        {
                            if (names.Count < 6) { string n = o.name; try { n = o.gridObject.wo.data.name; } catch { } names.Add($"{n} at ({o.transform.position.x:0}, {o.transform.position.z:0})"); }
                            if (o.isHidden) o.Show();
                            shown++;
                        }
                        catch { }
                    }
                    p.overwritableObjects.Clear();
                }
                if (shown > 0 && shownLogs++ < 8)
                    if (Plugin.Details.Value) Plugin.Log.LogInfo($"[autosave] a save is being written with {shown} thing(s) hidden under a {under} that is being placed ({string.Join("; ", names)}{(shown > names.Count ? "; and more" : "")}): shown for the save, so it holds them as they stand (hidden, the save would have lost them or kept them hidden after a load). The piece hides them again at its next move.");
            }
            catch (Exception ex) { if (shownLogs++ < 10) Plugin.Log.LogWarning("[autosave] showing what a placement hides, before a save: " + ex.Message); }
        }

        // (2) The list after a load.
        [HarmonyPatch(typeof(DataManager), "Awake"), HarmonyPostfix]
        private static void HookLoad(DataManager __instance) => __instance.OnLoadComplete += () => Plugin.Instance.StartCoroutine(AfterLoad());

        private static IEnumerator AfterLoad()
        {
            for (int i = 0; i < 120; i++) yield return null;
            yield return new WaitForSecondsRealtime(2f);
            try
            {
                var pm = PlacementManager.Instance;
                var all = UnityEngine.Object.FindObjectsOfType<Placeable>();   // active objects only: the pool's idle pieces are not among them
                int confirmed = 0, fresh = 0, waitingForBuild = 0;
                var never = new List<string>();
                var toolPieces = new List<Placeable>();   // pieces of the road and wall tool that the save took never set down
                var build = new List<string>();
                foreach (var p in all)
                {
                    if (p == null) continue;
                    if (p.hasBeenConfirmed) { confirmed++; continue; }
                    GridObject go = null;
                    try { go = p.GetComponent<GridObject>(); } catch { }
                    if (pm != null && go != null && pm.placementObject == go) continue;   // on the mouse now
                    bool loaded = false;
                    try { loaded = Traverse.Create(p).Field("isLoaded").GetValue<bool>(); } catch { }
                    if (!loaded) { fresh++; continue; }   // made since the load, not out of the save
                    string name = p.name;
                    try { var wo = p.GetComponent<WorldObject>(); if (wo != null && wo.data != null) name = wo.data.name; } catch { }
                    bool pooled = false;
                    try { pooled = go != null && go.poolable != null; } catch { }
                    string line = $"{name}{(pooled ? " (a pooled piece)" : "")} at ({p.transform.position.x:0}, {p.transform.position.z:0})";
                    if (p.hasBeenPlaced) { waitingForBuild++; if (build.Count < 8) build.Add(line); }
                    else
                    {
                        if (never.Count < 20) never.Add(line); else never.Add(null);
                        bool ofTheLineTool = false;
                        try { var w = p.GetComponent<WorldObject>(); ofTheLineTool = pooled && w != null && w.data != null && w.data.placementType == PlacementType.LINE; } catch { }
                        if (ofTheLineTool) toolPieces.Add(p);
                    }
                }
                int neverCount = never.Count;
                never.RemoveAll(x => x == null);
                string tail = $"{waitingForBuild} set down and waiting for the Build button{(build.Count > 0 ? " (" + string.Join("; ", build) + ")" : "")}, which the game means to keep; {fresh} not confirmed and made since the load; {confirmed} confirmed; {all.Length} looked at.";
                if (neverCount == 0)
                {
                    if (Plugin.Details.Value) Plugin.Log.LogInfo("[autosave] After the load: nothing came out of the save never set down. " + tail);
                }
                else
                    Plugin.Log.LogInfo($"[autosave] After the load: {neverCount} thing(s) came out of the save NEVER SET DOWN (saved while on the mouse): {string.Join("; ", never)}{(neverCount > never.Count ? "; and more" : "")}. {(toolPieces.Count > 0 ? toolPieces.Count + " of them piece(s) of the road or wall tool: taken away below. The rest listed only." : "Listed only: nothing is removed.")} " + tail);
                // A piece of the road or wall tool saved while the tool was up (on the mouse, or the line between its two
                // clicks) comes back never set down, and it comes back still HIDING whatever it was over when the save was
                // written: a piece being placed hides the things under it that may be built over (Placeable.PlacementMove ->
                // HideOverwritableRenderers), saves their names (savedHiddenGuids) and hides them again at the load
                // (SetReferences -> HideOnLoad). Nothing ever shows them again, since the piece is neither placed nor
                // cancelled: a stretch of road, a tree, standing there unseen. Jess, 2026-11-24, log 0a1c3b43, with two
                // pictures of roads with gaps: "a section of road, I know was there, cause I don't build roads with holes...
                // is missing!"; that load lists three such pieces. Each is cancelled the game's own way: what it hid is
                // shown, and the piece goes back to the pool. (Buildings and chests found so are still only listed.)
                foreach (var piece in toolPieces)
                {
                    if (piece == null) continue;
                    string what = "a piece";
                    try { var w = piece.GetComponent<WorldObject>(); if (w != null && w.data != null) what = w.data.name; } catch { }
                    var hid = new List<string>();
                    try
                    {
                        foreach (var o in piece.overwritableObjects)
                        {
                            if (o == null) continue;
                            string n = o.name;
                            try { if (o.gridObject != null && o.gridObject.wo != null && o.gridObject.wo.data != null) n = o.gridObject.wo.data.name; } catch { }
                            hid.Add($"{n} at ({o.transform.position.x:0}, {o.transform.position.z:0})");
                        }
                    }
                    catch { }
                    try
                    {
                        piece.PlacementCancelled();
                        Plugin.Log.LogInfo($"[autosave] After the load: a {what} of the road or wall tool, saved never set down, is taken away. It was hiding {hid.Count} thing(s){(hid.Count > 0 ? ": " + string.Join("; ", hid) + "; shown again" : " (so a gap seen in a road is not its doing)")}.");
                    }
                    catch (Exception ex) { Plugin.Log.LogWarning($"[autosave] taking a {what} of the road tool away after the load: {ex.Message}"); }
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[autosave] the list after the load: " + ex.Message); }
        }
    }
}
