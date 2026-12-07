using System;
using System.Collections.Generic;
using BehaviorDesigner.Runtime;
using HarmonyLib;
using Nielsen;
using UnityEngine;

using FabledomFixes;

namespace FabledomTreeBudget   // type names kept: the Tailor finds FabledomTreeBudget.Dormant by name
{
    // BehaviorManager.Tick() (no arguments) runs Tick(tree) on every tree in its list. This replaces that loop
    // with a round-robin slice of at most TreesPerTick trees, carrying a cursor between ticks so every tree gets
    // its turn in order. Trees added or removed during a tick are handled: the list is re-checked after each
    // tree, and the cursor only moves on if the tree it just ran is still in that slot.
    //
    // Priority Low so the profiler's timing prefix (normal priority) has already run before this one returns false.
    //
    // A fight (Jess, 2026-11-15: "In battle we need their decision trees to run much more often I think. Can we steal from
    // everyone else? do we know when battle is happening?"). The engine ticks about 4.6 times a second; with the slice
    // above a town of 560 trees gave every tree, a soldier's too, a decision every half second, where the game alone
    // would give one every 0.22 s. While any soldier, raider or monster is attacking (and for a few seconds after), every
    // fighter's tree runs at every tick of the engine and BattleExtraTicks times between two ticks, and what that costs
    // is taken from the others' slice, which is not let under TreesPerTick: the town decides a little slower while the
    // army fights. Fighters are whoever has a Fighter part and is no worker: your soldiers and hero, raiders, garrisons,
    // trolls, monsters.
    [HarmonyPatch]
    internal static class TreeBudget
    {
        // The manager keeps its live trees in a private list; the per-tree Tick is private too.
        private static readonly AccessTools.FieldRef<BehaviorManager, List<BehaviorManager.BehaviorTree>> Trees =
            AccessTools.FieldRefAccess<BehaviorManager, List<BehaviorManager.BehaviorTree>>("behaviorTrees");
        private static readonly Action<BehaviorManager, BehaviorManager.BehaviorTree> TickOne =
            AccessTools.MethodDelegate<Action<BehaviorManager, BehaviorManager.BehaviorTree>>(
                AccessTools.Method(typeof(BehaviorManager), "Tick", new[] { typeof(BehaviorManager.BehaviorTree) }));

        private static int cursor;
        private static float lastTickGameTime = -1f, lastTickDt = 0.2f;

        // --- the fight --------------------------------------------------------------------------------------------
        private static readonly Dictionary<Behavior, bool> fighterTrees = new Dictionary<Behavior, bool>();
        private static readonly List<Behavior> fightersNow = new List<Behavior>();
        private static bool battle; private static float battleChecked = -10f, battleSeen = -100f, battleBegan, lastFighterTick;
        private static int battleLogs, fighterRuns, extraRuns, othersBudgetLast;

        private static bool IsFighter(Behavior b)
        {
            if (b == null) return false;
            if (!fighterTrees.TryGetValue(b, out bool f))
            {
                if (fighterTrees.Count > 4000) fighterTrees.Clear();   // the dead and gone
                var fi = b.GetComponent<Fighter>();
                f = fi != null && fi.unit != null && fi.unit.worldObject != null && fi.unit.worldObject.data != null && !WO_ID.IsWorkerId(fi.unit.worldObject.data.id);
                fighterTrees[b] = f;
            }
            return f;
        }

        // A fight is on while any fighter who is no worker is attacking, and for BattleLingerSeconds after the last blow
        // seen; looked for twice a second.
        internal static bool Battle()
        {
            if (!Plugin.BattleFighters.Value) return false;
            float now = Time.unscaledTime;
            if (now - battleChecked < 0.5f) return battle;
            battleChecked = now;
            try
            {
                var all = Fighter.Instances;
                if (all != null)
                    for (int i = 0; i < all.Count; i++)
                    {
                        var f = all[i];
                        if (f == null || f.state != Fighter.State.ATTACKING || f.unit == null || f.unit.worldObject == null || f.unit.worldObject.data == null) continue;
                        if (WO_ID.IsWorkerId(f.unit.worldObject.data.id)) continue;
                        battleSeen = now; break;
                    }
            }
            catch { }
            bool on = now - battleSeen < Mathf.Max(1f, Plugin.BattleLingerSeconds.Value);
            if (on != battle)
            {
                battle = on;
                if (on) { battleBegan = Time.time; fighterRuns = extraRuns = 0; }   // game time: a pause is no part of the fight
                if (battleLogs++ < 12)
                    if (Plugin.Details.Value) Plugin.Log.LogInfo(on
                        ? $"[treebudget] a fight: every fighter's tree runs at each tick of the engine and {Mathf.Clamp(Plugin.BattleExtraTicks.Value, 0, 4)} time(s) between two ticks; the others share what is left of the budget, not under {Plugin.TreesPerTick.Value} a tick."
                        : $"[treebudget] the fight is over after {Time.time - battleBegan:0} game second(s): {fightersNow.Count} fighter tree(s) at the end, {fighterRuns} run(s) at the engine's ticks and {extraRuns} between them; the others had {othersBudgetLast} a tick. Back to the common round.");
            }
            return battle;
        }

        // The fighters' trees, run now. Through the manager's own Tick(Behavior), which looks whether the tree is still
        // enabled: one that died or was put away since the list was made is passed over.
        private static int RunFighters(BehaviorManager bm, List<BehaviorManager.BehaviorTree> list)
        {
            fightersNow.Clear();
            for (int i = 0; i < list.Count; i++) { var b = list[i] != null ? list[i].behavior : null; if (IsFighter(b)) fightersNow.Add(b); }
            for (int i = 0; i < fightersNow.Count; i++) bm.Tick(fightersNow[i]);
            lastFighterTick = Time.time;
            return fightersNow.Count;
        }

        // Between two ticks of the engine (the plugin's Update): the fighters again, BattleExtraTicks times, evenly spaced
        // in game time (nothing while the game is paused).
        internal static void BetweenTicks()
        {
            if (!battle || !Plugin.BattleFighters.Value) return;
            int extra = Mathf.Clamp(Plugin.BattleExtraTicks.Value, 0, 4);
            if (extra <= 0 || Time.timeScale <= 0f) return;
            float step = lastTickDt / (extra + 1);
            float now = Time.time;
            if (now - lastFighterTick < step || now - lastTickGameTime >= lastTickDt - step * 0.5f) return;   // not yet, or the engine's own tick is about due
            var bm = BehaviorManager.instance; var list = bm != null ? Trees(bm) : null;
            if (list == null) return;
            extraRuns += RunFighters(bm, list);
        }

        // Counters for the periodic log line.
        private static int ticks, treesTicked, slicedTicks;
        private static float lastStats = -1f;
        private static long budgetSum;   // for the average budget in the log line

        [HarmonyPatch(typeof(BehaviorManager), nameof(BehaviorManager.Tick), new Type[0]), HarmonyPrefix, HarmonyPriority(Priority.Low)]
        private static bool BeforeTick(BehaviorManager __instance)
        {
            ticks++;
            // Game time since the previous tick: how much of the decision interval one tick uses up.
            float now = Time.time;
            float dt = lastTickGameTime < 0f ? 0.2f : now - lastTickGameTime;
            lastTickGameTime = now;
            if (dt > 0.01f && dt < 2f) lastTickDt = dt;   // ignore the first tick, pauses and load hitches

            var list = Trees(__instance);
            if (list == null) return true;
            int count = list.Count;
            bool enabled = Plugin.TreeBudgetEnabled.Value;
            int budget = Budget(count);
            budgetSum += budget;
            treesTicked += enabled ? Math.Min(count, budget) : count;

            // Off, or a town small enough that every tree fits in the budget: let the game do its own loop (every tree,
            // the fighters with them; a fight then only adds the runs between ticks).
            bool fight = Battle();
            if (!enabled || count <= budget) { if (fight) lastFighterTick = now; return true; }

            slicedTicks++;
            // a fight: the fighters first, all of them; their runs (this one and those between ticks) come out of the
            // others' slice
            if (fight)
            {
                int fighters = RunFighters(__instance, list);
                fighterRuns += fighters;
                budget = Math.Max(Math.Min(budget, Plugin.TreesPerTick.Value), budget - fighters * (1 + Mathf.Clamp(Plugin.BattleExtraTicks.Value, 0, 4)));
                othersBudgetLast = budget;
                count = list.Count;
            }
            if (cursor >= count) cursor = 0;
            for (int n = 0, looked = 0; n < budget && list.Count > 0 && looked <= list.Count; looked++)
            {
                if (cursor >= list.Count) cursor = 0;
                var tree = list[cursor];
                if (fight && tree != null && IsFighter(tree.behavior)) { cursor++; continue; }   // had its turn above
                n++;
                TickOne(__instance, tree);
                // If the tree left the list during its tick (died, restarted, paused), the next tree now sits at
                // the cursor, so only advance when the slot still holds the one we ran.
                if (cursor < list.Count && ReferenceEquals(list[cursor], tree)) cursor++;
            }
            return false;
        }

        // Trees per tick: the configured floor, raised so that every tree gets a turn within DecisionIntervalGameSeconds.
        // Ticks are a fixed slice of game time, so the share of the list to run each tick is (tick length / interval).
        private static int Budget(int treeCount)
        {
            int budget = Plugin.TreesPerTick.Value;
            float interval = Plugin.DecisionIntervalGameSeconds.Value;
            if (interval > 0f) budget = Math.Max(budget, Mathf.CeilToInt(treeCount * lastTickDt / interval));
            return Math.Max(1, budget);
        }

        internal static void LogStats(float periodSeconds)
        {
            float now = Time.realtimeSinceStartup;
            float elapsed = lastStats < 0f ? periodSeconds : now - lastStats;
            lastStats = now;

            var bm = BehaviorManager.instance;
            int trees = bm != null && Trees(bm) != null ? Trees(bm).Count : 0;
            if (trees == 0 && ticks == 0) { ticks = treesTicked = slicedTicks = 0; return; }   // menu or loading

            float ticksPerSecond = elapsed > 0f ? ticks / elapsed : 0f;
            string budget;
            if (!Plugin.TreeBudgetEnabled.Value) budget = "budget OFF";
            else if (slicedTicks == 0) budget = $"budget {Budget(trees)} not reached";
            else
            {
                int perTick = (int)(budgetSum / Math.Max(1, ticks));
                float every = perTick > 0 ? (float)trees / perTick : 0f;
                float seconds = ticksPerSecond > 0f ? every / ticksPerSecond : 0f;
                budget = $"budget {perTick}/tick -> each tree every {every:0.0} ticks (~{seconds:0.00} s real, ~{every * lastTickDt:0.00} s game)";
            }

            // the budget on and never reached since the last look, or only just (a tree still runs two ticks in three or
            // better): nothing to tell. A kingdom of a hundred trees over a budget of a hundred wrote this once a minute.
            if (Plugin.TreeBudgetEnabled.Value && (slicedTicks == 0 || trees * Math.Max(1, ticks) < 1.5f * budgetSum)) { ticks = treesTicked = slicedTicks = 0; budgetSum = 0; return; }
            int pop = Worker.Instances != null ? Worker.Instances.Count : 0;
            int unemployed = 0;
            try { unemployed = Worker.GetUnemployedCount(); } catch { }
            string share = pop > 0 ? $"{100 * unemployed / pop}%" : "-";

            Plugin.Log.LogInfo($"[treebudget] trees {trees}, {ticksPerSecond:0.0} ticks/s, {budget}; " +
                               $"fablings {pop}, unemployed {unemployed} ({share}); evaluations/s {treesTicked / Math.Max(elapsed, 0.01f):0}");
            ticks = treesTicked = slicedTicks = 0;
            budgetSum = 0;
        }
    }
}
