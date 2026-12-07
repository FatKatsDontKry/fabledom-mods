using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Lowscope.Saving;
using Lowscope.Saving.Components;
using Lowscope.Saving.Core;
using Lowscope.Saving.Data;

namespace FabledomFixes
{
    // Roads built since the last load vanish on the next load (Jess, 2026-10-28; the base game, before any mod).
    // The save system keeps one record per spawned prefab (roads, buildings, units) in a per-scene instance manager.
    // With its "clean empty saved prefabs" setting on, a record is written only when the prefab's saveable has loaded
    // or saved component data in this session, and on load a record is skipped unless some component data exists for
    // it ("Didnt load cus there was nothing saved on this prefab" in the log). An instance loaded from an older save
    // always counts as having loaded data, which is why old roads survive; a road placed this session only counts once
    // its components have saved something, and if they never do, its record is dropped at the next save and the road
    // is gone. KeepEmptySavedPrefabs turns the cleaning off, so every spawned prefab is written and respawned whether
    // or not its components saved anything. AuditSaves logs, at every save and load, how many instances were written
    // and how many had no data, so the cause shows in the log either way.
    [HarmonyPatch]
    internal static class SavedPrefabs
    {
        internal static ConfigEntry<bool> KeepEmpty, Audit;
        private static readonly Dictionary<string, string> lastAudit = new Dictionary<string, string>();
        private static string lastPool;
        private static int detailsSaid;

        internal static void Bind(ConfigFile config)
        {
            KeepEmpty = config.Bind("Fixes", "KeepEmptySavedPrefabs", true,
                "Save and respawn every placed object even when its components saved no data. Off, the save system drops such objects " +
                "at the next save (roads built since the last load vanished).");
            Audit = config.Bind("Fixes", "AuditSaves", false,
                "Log, at every save and load, how many spawned objects the save system wrote or respawned and how many had no saved data.");
        }

        internal static void Apply()
        {
            if (!KeepEmpty.Value) return;
            try
            {
                var s = SaveSettings.Get();
                if (Plugin.Details.Value) Plugin.Log.LogInfo($"Saved prefabs: the game's cleanEmptySavedPrefabs was {s.cleanEmptySavedPrefabs}; now off, so every placed object is kept.");
                s.cleanEmptySavedPrefabs = false;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Saved prefabs: " + ex.Message); }
        }

        private static Dictionary<SavedInstance, SaveInstanceManager.SpawnInfo> Spawned(SaveInstanceManager m) =>
            Traverse.Create(m).Field("spawnInfo").GetValue<Dictionary<SavedInstance, SaveInstanceManager.SpawnInfo>>();

        // Before the instance list is written: keep the setting off (it is read at save time), and count what is about to go out.
        [HarmonyPatch(typeof(SaveInstanceManager), nameof(SaveInstanceManager.OnSave)), HarmonyPrefix]
        private static void BeforeSave(SaveInstanceManager __instance)
        {
            try
            {
                if (KeepEmpty.Value) SaveSettings.Get().cleanEmptySavedPrefabs = false;
                if (!Audit.Value) return;
                var spawned = Spawned(__instance);
                int changes = Traverse.Create(__instance).Field("changesMade").GetValue<int>();
                if (spawned == null) { Plugin.Log.LogInfo($"Save audit ({__instance.SceneID}): no instance table; changes {changes}."); return; }
                int total = 0, noData = 0, roads = 0, roadsNoData = 0, roadsNoDataActive = 0;
                var samples = new List<string>();
                var details = new List<string>();
                foreach (var kv in spawned)
                {
                    if (kv.Key == null || kv.Key.Saveable == null) continue;
                    total++;
                    var st = Traverse.Create(kv.Key.Saveable);
                    bool loaded = st.Property("HasLoadedAnyComponents").GetValue<bool>();
                    bool saved = st.Property("HasSavedAnyComponents").GetValue<bool>();
                    bool road = (kv.Value.filePath ?? "").IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (road) roads++;
                    if (!loaded && !saved)
                    {
                        noData++;
                        if (road) { roadsNoData++; try { if (kv.Key.Saveable.gameObject.activeSelf) roadsNoDataActive++; } catch { } }
                        if (samples.Count < 5) samples.Add(kv.Value.filePath + " [" + kv.Value.saveIdentification + "]");
                        if (road && details.Count < 3) details.Add(Describe(kv.Key.Saveable));
                    }
                }
                // Said at a session's first save and again only when its telling count changes (below): with
                // AuditSaves on it was written whole at every autosave, the same figures each time (log 9a464a2a,
                // 2026-11-24: 225 lines and 197 KB of an 854 KB log, three of them a kilobyte each).
                // (The first cut keyed on the count of objects with no data, which falls a little at every save as things
                // save for the first time: six of six saves still spoke in log bfcbea82. What the audit is for is a road
                // piece in use that saved nothing, the vanishing road: that count alone.)
                string auditKey = roadsNoDataActive.ToString();
                string scene = __instance.SceneID ?? "";
                string auditWas;
                if (lastAudit.TryGetValue(scene, out auditWas) && auditWas == auditKey) return;
                lastAudit[scene] = auditKey;
                Plugin.Log.LogInfo($"Save audit ({__instance.SceneID}): {total} spawned objects ({roads} road pieces), {noData} with no saved data ({roadsNoData} road pieces, {roadsNoDataActive} of them active){(noData > 0 ? $"; {(KeepEmpty.Value ? "kept" : "the game would drop these")}: {string.Join(", ", samples)}" : "")}; changes since last write {changes}{(changes <= 0 ? " (the game skips rewriting the table)" : "")}.");
                if (detailsSaid++ < 2) foreach (var d in details) Plugin.Log.LogInfo("Save audit, a road piece that saved nothing: " + d);
                Plugin.Log.LogInfo("Save audit: said again only when the number of road pieces in use that saved nothing changes (it is " + roadsNoDataActive + ").");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Save audit: " + ex.Message); }
        }

        // Road pieces are pooled objects (LinePlacementManager spawns them from the object pool), and the pool saves its
        // active pieces itself at the start of a write to disk and wipes the idle ones; this logs that pass.
        [HarmonyPatch(typeof(ObjectPoolManager), "OnBeginWriteToDisk"), HarmonyPostfix]
        private static void AfterPoolSave(ObjectPoolManager __instance)
        {
            try
            {
                if (!Audit.Value) return;
                var pooled = Traverse.Create(__instance).Field("pooledSaveables").GetValue<List<Saveable>>();
                if (pooled == null) { Plugin.Log.LogInfo("Pool save: no pooled saveables list."); return; }
                int active = 0, idle = 0, roadsActive = 0, roadsIdle = 0, saved = 0;
                foreach (var sv in pooled)
                {
                    if (sv == null) continue;
                    bool road = sv.name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (sv.gameObject.activeSelf) { active++; if (road) roadsActive++; if (Traverse.Create(sv).Property("HasSavedAnyComponents").GetValue<bool>()) saved++; }
                    else { idle++; if (road) roadsIdle++; }
                }
                string poolKey = (active - saved).ToString();   // once, and when the number of active pieces without saved data changes
                if (poolKey == lastPool) return;
                lastPool = poolKey;
                Plugin.Log.LogInfo($"Pool save: {pooled.Count} pooled saveables, {active} active ({roadsActive} road pieces; {saved} saved component data), {idle} idle ({roadsIdle} road pieces, wiped).");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Pool save audit: " + ex.Message); }
        }

        // Why a saveable saved nothing (2026-10-29: every object spawned this session, roads among them, saved no component
        // data while every loaded one did; the saveable's own state tells which test in its save request turned it away).
        private static string Describe(Saveable sv)
        {
            try
            {
                var t = Traverse.Create(sv);
                var ids = t.Field("saveableComponentIDs").GetValue<List<string>>() ?? new List<string>();
                var objs = t.Field("saveableComponentObjects").GetValue<List<ISaveable>>() ?? new List<ISaveable>();
                bool listed = false;
                try { var all = Traverse.Create(typeof(SaveMaster)).Field("saveables").GetValue<List<Saveable>>(); listed = all != null && all.Contains(sv); } catch { }
                var parts = new List<string>();
                for (int i = 0; i < objs.Count; i++)
                {
                    string cond = "?", len = "?";
                    try { cond = objs[i] == null ? "null" : objs[i].OnSaveCondition().ToString(); } catch (Exception ex) { cond = "threw " + ex.GetType().Name; }
                    try { len = objs[i] == null ? "-" : (objs[i].OnSave() ?? "").Length.ToString(); } catch (Exception ex) { len = "threw " + ex.GetType().Name; }
                    parts.Add($"{(objs[i] == null ? "null" : objs[i].GetType().Name)} id='{(i < ids.Count ? ids[i] : "?")}' condition={cond} data={len}");
                }
                return $"{sv.name}: id='{sv.SaveIdentification}', hasIdentification={sv.HasIdentification}, active={sv.gameObject.activeSelf}/{sv.gameObject.activeInHierarchy}, saveWhenDisabled={sv.SaveWhenDisabled}, manual={sv.ManualSaveLoad}, listed={listed}, hasLoaded={sv.HasLoaded}, components {objs.Count}: " + string.Join("; ", parts);
            }
            catch (Exception ex) { return "(" + ex.Message + ")"; }
        }

        // After the instance list is read: how many came back.
        [HarmonyPatch(typeof(SaveInstanceManager), nameof(SaveInstanceManager.OnLoad)), HarmonyPrefix]
        private static void BeforeLoad() { try { if (KeepEmpty.Value) SaveSettings.Get().cleanEmptySavedPrefabs = false; } catch { } }

        [HarmonyPatch(typeof(SaveInstanceManager), nameof(SaveInstanceManager.OnLoad)), HarmonyPostfix]
        private static void AfterLoad(SaveInstanceManager __instance, SaveGame saveGame)
        {
            if (!Audit.Value) return;
            try
            {
                var spawned = Spawned(__instance);
                int queued = Traverse.Create(__instance).Field("throttledSpawnList").GetValue<List<SaveInstanceManager.SpawnInfo>>()?.Count ?? 0;
                int listed = 0;
                try
                {
                    string raw = saveGame != null ? saveGame.Get(__instance.SaveID) : null;
                    if (!string.IsNullOrEmpty(raw)) { var data = UnityEngine.JsonUtility.FromJson<SaveInstanceManager.SaveData>(raw); listed = data?.infoCollection?.Count ?? 0; }
                }
                catch { }
                Plugin.Log.LogInfo($"Load audit ({__instance.SceneID}): {listed} objects in the save's table, {(spawned != null ? spawned.Count : 0)} spawned now, {queued} queued to spawn over the next frames.");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Load audit: " + ex.Message); }
        }
    }
}
