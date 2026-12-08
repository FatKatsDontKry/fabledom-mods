using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace FabledomFixes
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "fab.fabledomfixes";
        public const string Name = "Royal Repairs";   // "Fabledom Fixes" until 0.6.0; the id above and the config file keep the old name
        public const string Version = "0.6.1";

        internal static ManualLogSource Log;
        internal static Plugin Instance;
        // Tree budget (moved in from the Fabledom Tree Budget plugin, 0.4.0): see TreeBudget.cs and Dormant.cs.
        internal static ConfigEntry<bool> TreeBudgetEnabled;
        internal static ConfigEntry<bool> BattleFighters; internal static ConfigEntry<int> BattleExtraTicks; internal static ConfigEntry<float> BattleLingerSeconds;
        internal static ConfigEntry<int> TreesPerTick;
        internal static ConfigEntry<float> DecisionIntervalGameSeconds;
        internal static ConfigEntry<int> StatsEverySeconds;
        private float nextStats; private string boatsSaid;
        internal static ConfigEntry<bool> FixGlobalSickness;
        internal static ConfigEntry<bool> FixCarry;
        internal static ConfigEntry<bool> VerboseCarryLog;
        internal static ConfigEntry<bool> FixOverflow;
        internal static ConfigEntry<bool> FixHousing;
        internal static ConfigEntry<bool> VerboseOverflowLog;
        internal static ConfigEntry<bool> GuardFalls;
        internal static ConfigEntry<bool> MoreBuilders;
        internal static ConfigEntry<float> ExtraBuilderShare;
        internal static ConfigEntry<bool> MarketEmptyToggles;
        internal static ConfigEntry<bool> PromisedInTooltip;
        internal static ConfigEntry<bool> DischargedLookAgain;
        internal static ConfigEntry<bool> FixRelocate;
        internal static ConfigEntry<bool> HoldAutosaveWhilePlacing;
        internal static ConfigEntry<bool> PriorityAddsSpots;
        internal static ConfigEntry<bool> PriorityKeepsMaterials;
        internal static ConfigEntry<bool> CleanPriorityCallOff;
        internal static ConfigEntry<bool> LaborersSmallestLoad;
        internal static ConfigEntry<bool> LettersWaitForFinishedBuildings;
        // The log (2026-12-07, for the public build): with Details off a session's log is the start-up line, warnings and
        // errors; with it on, what each fix did as it did it. Read at each line, so it can be switched with the game running
        // by anything that reloads the file. The ledger is a hunt's tool (it takes a stack trace at every change of a store
        // and of the kingdom's count): its patches are made only when its switch is on at the start.
        internal static ConfigEntry<bool> Details, Ledger;
        private static int fixesOn; private static readonly System.Collections.Generic.List<string> fixesOff = new System.Collections.Generic.List<string>();
        private static bool Fix(ConfigEntry<bool> setting) { if (setting.Value) { fixesOn++; return true; } fixesOff.Add(setting.Definition.Key); return false; }
        internal static ConfigEntry<bool> FetchNearestFullLoad;
        internal static ConfigEntry<float> MarketEmptyOffsetX, MarketEmptyOffsetY, MarketEmptyWidth, MarketEmptyArrowGap;

        // The Sickness mod's prefix skips KingdomManager.DailySickness while it is on, so this fix's change to that method
        // never runs then; Sickness applies the debuff in its own roll (audit patch-overlaps-2026-12-03, 1.3). Start runs
        // after every plugin's Awake, so the Sickness mod is known by then if it is installed.
        private static bool sicknessCheck;
        private void Start()
        {
            if (!sicknessCheck) return;
            bool sicknessOn = false;
            try { sicknessOn = BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("fab.fabledomsickness", out var info) && info.Instance != null && info.Instance.Config[new BepInEx.Configuration.ConfigDefinition("Sickness", "Enabled")].BoxedValue is bool on && on; } catch { }
            if (Details.Value) Log.LogInfo(sicknessOn ? "Global sickness fix: stands aside while the Sickness mod is on (it rolls sickness itself and applies the debuff in its own roll)." : "Global sickness fix applied.");
        }

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            // BepInEx writes the whole config file at every Bind unless told not to (its ConfigFile.Bind ends
            // "if (SaveOnConfigSet) Save();", and a stored value unlike the default writes it once more), so a plugin's
            // file was written once and more for every setting it has, at every start: longer with each setting added
            // (2026-11-24: "The BepInEx load time is getting longer and longer"). The writing is held while the
            // settings are declared, the file is written once after them, and the writing is switched on again, so a
            // value set while the game runs is saved as before. The times go to the log.
            var startClock = System.Diagnostics.Stopwatch.StartNew();
            Config.SaveOnConfigSet = false;

            FixGlobalSickness = Config.Bind("Fixes", "GlobalSicknessDebuff", true,
                "Make the Global sickness debuff actually double the daily sickness risk. " +
                "The game doubles a local copy but then tests the undoubled config value.");

            FixCarry = Config.Bind("Fixes", "KeepCarriedGoods", true,
                "Don't delete what a fabling is carrying when their task is cut off. Gatherers take the load " +
                "to their workplace before a break; haulers' loads snap back to where they were picked up.");
            VerboseCarryLog = Config.Bind("Fixes", "VerboseCarryLog", false,
                "Log every load the carry fix returns (useful while testing).");

            FixOverflow = Config.Bind("Fixes", "KeepOverflowingDeliveries", true,
                "Stop deliveries overflowing a full store. Fetch trips (marketeers, shopkeepers, production inputs, house coal and food) " +
                "are sized by the room left at the destination net of loads already on their way, and whatever still does not fit " +
                "is returned instead of deleted.");
            VerboseOverflowLog = Config.Bind("Fixes", "VerboseOverflowLog", false,
                "Log every fetch trimmed to the room left (useful while testing). Loads that did not fit are always logged.");

            GuardFalls = Config.Bind("Fixes", "GuardFalls", true,
                "Stop fablings falling through the world. Teleports and pathfinding moves that would drop a fabling at the map's " +
                "origin or below the ground are refused, and any fabling found under or off the map is put back at its home's door " +
                "(else the Embassy's, else the map's centre). A fallen fabling never gets a path and moves goods without walking.");

            FixHousing = Config.Bind("Fixes", "RehousePhantomTenants", true,
                "After a load and every so often, a fabling whose house is full and does not actually hold them is moved to a house " +
                "with room. Without this such fablings count toward the population while holding no bed, so housing looks full and " +
                "no newcomers of that class ever arrive.");

            MoreBuilders = Config.Bind("Fixes", "MoreBuildersBuildFaster", true,
                "The game builds every site at one flat rate however many labourers hammer on it. With this, each extra builder adds " +
                "ExtraBuilderShare of what the previous one added: at 0.5, two builders build at 1.5x, three at 1.75x, four at 1.875x.");
            ExtraBuilderShare = Config.Bind("Fixes", "ExtraBuilderShare", 0.5f,
                "Each extra builder's contribution as a share of the previous builder's (0.5 = halving, diminishing returns).");

            PriorityAddsSpots = Config.Bind("Fixes", "PriorityAddsConstructionSpots", true,
                "Prioritising a building that has a single construction spot adds one more, so two laborers fetch for it and build it. " +
                "A building with two or more spots of its own gets none. Turning priority off removes the extra spot once it is free.");
            PriorityKeepsMaterials = Config.Bind("Fixes", "PriorityKeepsMaterials", true,
                "Laborers carry a material to an unprioritised site only from what the stores hold beyond what the prioritised sites still lack. " +
                "The game's priority only orders which site a laborer picks; the others still carry off the same planks. With nothing prioritised nothing changes.");

            PromisedInTooltip = Config.Bind("Fixes", "PromisedInTooltip", true,
                "The top bar's tooltip for a resource says how much of it is promised to workers on their way to fetch it, beside the free stock the bar shows " +
                "and the game's checks for a mission, a letter or a cost ask.");
            MarketEmptyToggles = Config.Bind("Fixes", "MarketplaceEmptyToggles", true,
                "An Empty toggle under each Marketplace slot's dropdown, like the Granary's and the Town shop's Empty storage toggle. While a " +
                "slot's good is being emptied the marketeer stops restocking it and the granary and stockpile workers haul it out, that good " +
                "only. Without it, changing a slot's good deletes whatever the slot held, and so does losing a marketeer.");
            MarketEmptyOffsetX = Config.Bind("Fixes", "MarketplaceEmptyToggleOffsetX", 0f, "Nudge the slot toggles across in the panel, in pixels, if they sit badly.");
            MarketEmptyWidth = Config.Bind("Fixes", "MarketplaceEmptyToggleWidth", 120f, "Width in pixels of the toggle and its label, which sit at the right end of each slot's dropdown, left of the arrow.");
            MarketEmptyArrowGap = Config.Bind("Fixes", "MarketplaceEmptyToggleArrowGap", 28f, "Space in pixels left for the dropdown's arrow to the right of the toggle.");
            MarketEmptyOffsetY = Config.Bind("Fixes", "MarketplaceEmptyToggleOffsetY", 0f, "Nudge the slot toggles up or down in the panel, in pixels.");
            DischargedLookAgain = Config.Bind("Fixes", "DischargedPatientsLookAgain", true,
                "A patient who loses their bed while still sick (a doctor dismissed, the hospital closed) is sent back outside to look for another hospital. The game leaves them standing inside with their treatment stalled until the sickness kills them.");
            FixRelocate = Config.Bind("Fixes", "RelocateHouses", true,
                "A house (the Barracks too) being moved can be put down. The game's placement tooltip reads the last building placed, not the one being moved, and with nothing placed since the load it fails on every move, so the moved house can never be set down.");

            HoldAutosaveWhilePlacing = Config.Bind("Fixes", "HoldAutosaveWhilePlacing", true,
                "An autosave that comes due while a building or a chest is on the mouse (not the road, wall or area tools) is held " +
                "and written the moment the placement ends. The game saves the thing as it stands, never set down: loaded, it is grey where the " +
                "mouse was and nothing finishes or removes it. Also lists, after each load, anything that came out of the save that way.");

            CleanPriorityCallOff = Config.Bind("Fixes", "CleanPriorityCallOff", true,
                "A laborer called away to a prioritised site first delivers a load he has in hand; a load only promised to him is let go and " +
                "taken off the old site's count. The game sends him off with the load, to a site that may have no use for it: errors, the load " +
                "lost or returned, and the site he left waiting for a load that never comes.");
            LettersWaitForFinishedBuildings = Config.Bind("Fixes", "LettersWaitForFinishedBuildings", true,
                "A letter that asks for a building (Feeling adventurous and its Embassy, some three dozen in all) comes only once that building " +
                "stands finished. The game counts a building site as the building, so the letter and its deadline can come before the building can be used.");
            LaborersSmallestLoad = Config.Bind("Fixes", "LaborersSmallestLoad", true,
                "A laborer makes a trip only for at least 3 of a material, or for all the site still needs of it when that is less than 3. " +
                "The game sends him across the town for a single unit when no full load is to be had.");
            FetchNearestFullLoad = Config.Bind("Fixes", "FetchNearestFullLoad", true,
                "A production worker fetching supplies goes to the store that gives him the most goods for the walk: the load he would take there over the squares to it, " +
                "near and far stores weighed alike (no walk counted under 5 squares). The game takes the fullest store within 15 squares and otherwise the nearest, however little it holds. " +
                "A store set to be emptied counts twice over. Stockpile, granary, shop and market workers, heads of houses, palace keepers, the Inn and the Cafe keep the game's rule.");

            // Late-game frame time: decision trees and dormant unemployed fablings (fabledom-mods.md, Mod 5).
            TreeBudgetEnabled = Config.Bind("TreeBudget", "Enabled", true,
                "Cap the number of decision trees evaluated per tick and go round them in turn. Off = the game's behaviour (every tree, every tick), " +
                "which at 1,800+ fablings is 30-60 ms of every frame.");
            TreesPerTick = Config.Bind("TreeBudget", "TreesPerTick", 100,
                "Fewest trees evaluated per tick when Enabled. Towns with fewer trees than this are unaffected.");
            DecisionIntervalGameSeconds = Config.Bind("TreeBudget", "DecisionIntervalGameSeconds", 0.5f,
                "Longest a fabling waits between decisions, in game seconds (0 = no limit, TreesPerTick alone). The per-tick budget " +
                "is sized from this each tick, so the interval holds at any game speed or frame rate; the tree cost per frame then " +
                "grows with game speed, not with population. 1 s costs workers a few percent of their output (they pause that long " +
                "at each stop); 0.5 s halves that and doubles the tree cost.");
            BattleFighters = Config.Bind("TreeBudget", "BattleFighters", true,
                "While a fight is on (any soldier, raider or monster attacking), every fighter's decision tree runs at every tick of the engine, " +
                "and the others share what is left of the budget, never under TreesPerTick. Off = fighters wait their turn in the round like everyone.");
            BattleExtraTicks = Config.Bind("TreeBudget", "BattleExtraTicks", 1,
                "In a fight, how many more times a fighter's tree runs between two ticks of the engine (0 to 4). 1 = about nine decisions a second for a fighter, " +
                "where the round gave two; each extra run is taken from the others' share too.");
            BattleLingerSeconds = Config.Bind("TreeBudget", "BattleLingerSeconds", 6f,
                "How long after the last blow seen the fight still counts as on.");
            StatsEverySeconds = Config.Bind("TreeBudget", "StatsEverySeconds", 0,
                "Log tree count, ticks per second, the dormant count and the unemployed share this often (0 = never).");
            if (TreesPerTick.Value < 1) TreesPerTick.Value = 1;
            if (DecisionIntervalGameSeconds.Value < 0f) DecisionIntervalGameSeconds.Value = 0f;
            FabledomTreeBudget.Dormant.Bind(Config);

            Boats.Bind(Config);
            SavedPrefabs.Bind(Config);

            Details = Config.Bind("Logs", "Details", false,
                "Write what each fix does to the log as it does it (a load cut short, a fetch chosen, a site passed over, a fabling woken). Off: the log holds the start-up line, warnings and errors. Turn it on when hunting a bug or when asked for a log.");
            Ledger = Config.Bind("Logs", "ResourceLedger", false,
                "A bug hunt's tool, slow: every change to a store and to the kingdom's count of a resource is entered with who called it, and the count is set beside the stores every minute. Leave it off unless asked. Read when the game starts.");
            long bindsAndBatchMs = startClock.ElapsedMilliseconds, saveMs = -1;
            try { var saveClock = System.Diagnostics.Stopwatch.StartNew(); Config.Save(); saveMs = saveClock.ElapsedMilliseconds; }
            catch (System.Exception saveEx) { Log.LogWarning("Writing the config file once: " + saveEx.Message); }
            Config.SaveOnConfigSet = true;
            long configDoneMs = startClock.ElapsedMilliseconds;
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(FabledomTreeBudget.TreeBudget));
            harmony.PatchAll(typeof(FabledomTreeBudget.Dormant));
            if (Details.Value) Log.LogInfo($"Tree budget {(TreeBudgetEnabled.Value ? $"ON, at least {TreesPerTick.Value} trees per tick, a decision at least every {DecisionIntervalGameSeconds.Value:0.##} game seconds" : "OFF")}; " +
                        $"dormant unemployed {(FabledomTreeBudget.Dormant.Enabled.Value ? $"ON, ambient pool {FabledomTreeBudget.Dormant.AmbientCount.Value}" : "OFF")}; " +
                        $"boats: crowded stop {(Boats.NoCrowdedStop.Value ? "off" : "game's")}, look-ahead {(Boats.LookAhead.Value > 0f ? Boats.LookAhead.Value.ToString("0.#") : "game's")}.");
            harmony.PatchAll(typeof(LocateCamera));   // no switch: read once at the load it would be a constant
            if (Fix(PriorityAddsSpots))
            {
                harmony.PatchAll(typeof(PrioritySpots));
                if (Details.Value) Log.LogInfo("Priority adds a construction spot to a building that has only one.");
            }
            if (Fix(PriorityKeepsMaterials))
            {
                harmony.PatchAll(typeof(PriorityMaterials));
                if (Details.Value) Log.LogInfo("Prioritised sites keep their materials: an unprioritised site takes only what the stores hold beyond what the prioritised ones still lack.");
            }
            if (Fix(MoreBuilders))
            {
                harmony.PatchAll(typeof(BuildersFix));
                if (Details.Value) Log.LogInfo($"More builders build faster: 2 at {BuildersFix.Multiplier(2):0.00}x, 3 at {BuildersFix.Multiplier(3):0.00}x.");
            }
            if (Fix(FixGlobalSickness))
            {
                harmony.PatchAll(typeof(GlobalSicknessFix));
                sicknessCheck = true;   // said in Start, once every plugin is loaded: the Sickness mod may skip the game's roll
            }
            if (Fix(FixCarry))
            {
                harmony.PatchAll(typeof(CarryFix));
                if (Details.Value) Log.LogInfo("Carry fix applied.");
            }
            if (Fix(FixOverflow))
            {
                harmony.PatchAll(typeof(OverflowFix));
                if (Details.Value) Log.LogInfo("Overflow fix applied.");
            }
            if (SavedPrefabs.KeepEmpty.Value || SavedPrefabs.Audit.Value)
            {
                harmony.PatchAll(typeof(SavedPrefabs));
                SavedPrefabs.Apply();
                if (Details.Value) Log.LogInfo($"Saved prefabs: keep empty {(SavedPrefabs.KeepEmpty.Value ? "ON" : "off")}, audit {(SavedPrefabs.Audit.Value ? "ON" : "off")}.");
            }
            if (Fix(FixHousing))
            {
                harmony.PatchAll(typeof(HousingFix));
                StartCoroutine(HousingFix.Patrol());
                if (Details.Value) Log.LogInfo("Housing fix applied.");
            }
            if (Fix(GuardFalls))
            {
                harmony.PatchAll(typeof(FallGuard));
                StartCoroutine(FallGuard.Patrol());
                if (Details.Value) Log.LogInfo("Fall guard applied.");
            }
            harmony.PatchAll(typeof(HeroRaise));   // log lines only, no switch: the hero's fall, his raising and his sinking's end
            harmony.PatchAll(typeof(PromisedGhost));   // no switch: the game's own count, set right once at each load (2026-12-08)
            harmony.PatchAll(typeof(PromiseLeaks));   // no switch: the game's count kept right where a worker breaks off a fetch to eat
            if (Ledger.Value) { harmony.PatchAll(typeof(ResourceLedger)); Log.LogInfo("[ledger] The resource ledger is on ([Logs] ResourceLedger): a stack trace at every change of a store and of the kingdom's count. It slows the game; switch it off when the hunt is over."); }   // a hunt's tool, off unless asked for (2026-12-07): who changes the kingdom's count of a resource, and where it parts from the stores
            if (Fix(PromisedInTooltip))
            {
                harmony.PatchAll(typeof(PromisedTooltip));
                if (Details.Value) Log.LogInfo("The top bar's tooltip says what of a resource is promised to workers and what is free.");
            }
            if (Fix(MarketEmptyToggles))
            {
                harmony.PatchAll(typeof(MarketEmpty));
                if (Details.Value) Log.LogInfo("Marketplace empty toggles on.");
            }
            if (Fix(DischargedLookAgain))
            {
                harmony.PatchAll(typeof(HospitalDischarge));
                if (Details.Value) Log.LogInfo("Discharged patients look again.");
            }
            if (Fix(FixRelocate))
            {
                harmony.PatchAll(typeof(RelocateFix));
                if (Details.Value) Log.LogInfo("Relocating houses fixed.");
            }
            if (Fix(FetchNearestFullLoad))
            {
                harmony.PatchAll(typeof(BestTrip));
                if (Details.Value) Log.LogInfo("Production workers fetch from the store that gives the most goods for the walk.");
            }
            if (Fix(LettersWaitForFinishedBuildings))
            {
                harmony.PatchAll(typeof(LettersWaitForBuildings));
                if (Details.Value) Log.LogInfo("Letters that ask for a building wait until it stands finished.");
            }
            if (Fix(LaborersSmallestLoad))
            {
                harmony.PatchAll(typeof(SmallestLoad));
                if (Details.Value) Log.LogInfo($"A laborer's smallest load is {SmallestLoad.Least}, or all the site still needs of the material if that is less.");
            }
            if (Fix(CleanPriorityCallOff))
            {
                harmony.PatchAll(typeof(PriorityCallOff));
                if (Details.Value) Log.LogInfo("Priority call-offs are clean: a load in hand is delivered first, a load only promised is let go.");
            }
            if (Fix(HoldAutosaveWhilePlacing))
            {
                harmony.PatchAll(typeof(PlacingSaves));
                if (Details.Value) Log.LogInfo("Autosave held while a building or chest is on the mouse (not the road, wall or area tools); things loaded never set down are listed after a load.");
            }
            long patchesDoneMs = startClock.ElapsedMilliseconds;
            {
                long allMs = startClock.ElapsedMilliseconds; int settings = Config.Count;
                if (Details.Value) Log.LogInfo($"Start-up: {allMs / 1000f:0.0} s in all. {settings} settings declared and their batches run in {bindsAndBatchMs} ms with the file's writing held; the file written once in {saveMs} ms (until this build BepInEx wrote it at every setting, {settings} times and more a start: of the order of {settings * (saveMs < 0 ? 0 : saveMs) / 2000f:0.#} s if a write took half of this one on average, the file growing as it went); Harmony's patches {patchesDoneMs - configDoneMs} ms; the rest {allMs - patchesDoneMs} ms. The clock: {UnityEngine.Time.realtimeSinceStartup:0.0} s since the game began.");
                Log.LogInfo($"{Name} {Version}: {fixesOn} fixes on{(fixesOff.Count > 0 ? ", switched off in the settings: " + string.Join(", ", fixesOff) : "")}; tree budget {(TreeBudgetEnabled.Value ? "on" : "off")}, sleeping unemployed {(FabledomTreeBudget.Dormant.Enabled.Value ? "on" : "off")}. [Logs] Details in {Guid}.cfg writes what each one does as it does it.");
            }
        }

        private static int battleFaults;
        private static int ledgerFaults;
        private void Update()
        {
            try { FabledomTreeBudget.Dormant.Tick(); }
            catch (System.Exception ex) { Log.LogWarning("[dormant] tick: " + ex); }

            try { FabledomTreeBudget.TreeBudget.BetweenTicks(); }   // a fight: the fighters' trees again between two ticks of the engine
            catch (System.Exception ex) { if (battleFaults++ < 3) Log.LogWarning("[treebudget] between ticks: " + ex); }

            try { if (Ledger.Value) ResourceLedger.Tick(); }
            catch (System.Exception ex) { if (ledgerFaults++ < 3) Log.LogWarning("[ledger] look: " + ex); }

            try { Boats.Sweep(); }
            catch (System.Exception ex) { Log.LogWarning("[boats] sweep: " + ex.Message); }

            if (StatsEverySeconds.Value <= 0 || UnityEngine.Time.realtimeSinceStartup < nextStats) return;
            nextStats = UnityEngine.Time.realtimeSinceStartup + StatsEverySeconds.Value;
            try { var bm = BehaviorDesigner.Runtime.BehaviorManager.instance; if (bm == null || Nielsen.Worker.Instances == null || Nielsen.Worker.Instances.Count == 0) return; } catch { }   // the menu, or a save still loading: no fablings, nothing to report (seventeen pairs of empty lines in the log of 2026-11-16)
            if (UnityEngine.Time.timeScale <= 0f) return;   // paused: nothing moved, nothing to report (2026-11-08: "if I leave the game paused, the log gets really long")
            try { FabledomTreeBudget.TreeBudget.LogStats(StatsEverySeconds.Value); FabledomTreeBudget.Dormant.LogStats(); string boats = Boats.Status(); if (boats != boatsSaid) { boatsSaid = boats; Log.LogInfo("[" + boats + "]"); } }
            catch (System.Exception ex) { Log.LogWarning("[treebudget] stats: " + ex.Message); }
        }
    }
}
