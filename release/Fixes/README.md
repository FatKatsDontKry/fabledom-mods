# Royal Repairs

*Fabledom Fixes until 0.6.0: the same mod under its new name.*

Three Fabledom mods in one download: bug fixes and late-game performance for the base game, and two optional extras, Performance and Sickness. Each is its own DLL with its own config, so you can run any of them without the others. An extra works as soon as its DLL is in the folder; leave the DLL out if you don't want it.

By FatKatsDontKry (github.com/FatKatsDontKry). Royal Repairs 0.6.1, Performance 0.5.0, Sickness 0.1.1. Designed and play-tested by one person; the code is written with Claude, Anthropic's AI, in Claude Code. See "Before you install" below.

## New in 0.6.1: the name, and a top bar that is right after a load

Fabledom Fixes is Royal Repairs now, and its file is `RoyalRepairs.dll`. **If you have `FabledomFixes.dll` in `BepInEx/plugins`, delete it:** it is the same plugin under its old file name. Left there, BepInEx skips it with a warning and loads Royal Repairs, so nothing breaks; there is just no reason to keep it. Your settings are kept; the config file is still `fab.fabledomfixes.cfg`.

One fix is new: **the top bar's count after a load.** When a save was loaded, the game counted goods already promised to workers into the bar, and kept them there for the whole session after they were fetched: the bar showed more than the stores held until the next load. The count now starts a loaded game the way the game keeps it in play, as free stock.

## New since 0.5.1

If you are updating, this is what changed. Everything new is on unless it says otherwise, and each has its own switch.

**Changes to how the game plays** (not only mends; switch any of them off in `fab.fabledomfixes.cfg`):

- **Production workers fetch smarter** (`FetchNearestFullLoad`). A worker fetching supplies goes to the store that gives him the most goods for the walk. The game takes the fullest store within 15 squares and otherwise the nearest, however little it holds.
- **A laborer's smallest load is 3** (`LaborersSmallestLoad`), or all the site still needs if that is less. The game sends him across the town for a single plank.
- **Prioritised sites keep their materials** (`PriorityKeepsMaterials`). Laborers carry a material to an unprioritised site only from what the stores hold beyond what the prioritised sites still lack. The game's priority box only chose which site a laborer picked; it did not stop the others from taking the planks first.
- **Fights get the first call on the tree budget** (`[TreeBudget] BattleFighters`). While anyone is fighting, every fighter decides at every tick, so soldiers do not stand and take blows while waiting their turn.

**Mends:**

- **Priority call-offs are clean** (`CleanPriorityCallOff`). A laborer called away to a prioritised site first delivers the load he has in hand, and a load only promised to him is let go, where the game left both hanging.
- **The autosave waits while you are placing something** (`HoldAutosaveWhilePlacing`). An autosave that came due with a building or a chest on the mouse saved it as it stood, never set down; loaded, it was a grey ghost that nothing could finish or remove. The save is now written the moment the placement ends.
- **Letters wait for the finished building** (`LettersWaitForFinishedBuildings`). A letter that asks for a building (Feeling adventurous and its Embassy, some three dozen in all) came as soon as the building site was placed, deadline and all. It now comes once the building stands finished.
- **The kingdom's count stays right.** A worker who broke off a fetch to eat left his load lying in the store and missing from the kingdom's count for good; so did a fabling put to sleep by the dormancy below. Both give the count back what they held.
- **The top bar is right after a load.** The game counted goods promised to workers into the bar when a save was loaded and never took them out again, so the bar showed more than the stores held for the rest of the session. A loaded game now starts with the bar at free stock, as the game keeps it in play.
- **The top bar says what is on its way** (`PromisedInTooltip`). A resource's tooltip adds how much of it is reserved for workers already fetching it, beside the free stock the bar shows.
- **Locating something on a hill** no longer lifts the camera and drops it.
- **Fixed since 0.5.1 in things 0.5.1 already had:** the housing fix no longer "moves" a fabling into the same full house at every sweep; a fabling set back on the ground by the fall guard is no longer set down under it; a farm's fields and other attachments are confirmed again after the game kills something that is already gone (0.5.1 threw an error there); Performance's spaced-out ground check no longer carries a walker under the ground between checks.
- **Performance: a rest while paused** (`[Rest while paused] Enabled`). The game draws flat out while paused. After 5 seconds paused with nothing pressed or moved, or with its window not in front, it now draws 10 frames a second until you touch a key or the mouse.

**Defaults that changed.** A config file you already have keeps its values, so these only reach you if you change the line or delete it:

| File | Line | Was | Now |
| --- | --- | --- | --- |
| `fab.fabledomfixes.cfg` | `[TreeBudget] TreesPerTick` | 300 | 100 |
| `fab.fabledomfixes.cfg` | `[TreeBudget] StatsEverySeconds` | 60 | 0 (no log line) |
| `fab.fabledomfixes.cfg` | `[Dormant] AmbientCount` | 100 | 30 |
| `fab.fabledomsickness.cfg` | `[Sickness] LogDaily`, `LogWaiting` | true | false |

`[Fixes] PriorityExtraSpots` is gone: prioritising adds one spot to a building that has only one.

**A quieter log.** Each mod now writes one line when it loads, then only warnings and errors. `[Logs] Details = true` in a mod's config file brings back a line for each thing it does; turn it on before reporting a bug.

**If you have `FabledomLetters.dll` from the older download:** it is no longer part of this download and is not updated. The copy you have keeps working beside these three; keep it if you like what it does, or delete it. Letters already answered stay answered either way.

## Royal Repairs

Bug fixes for things the base game gets wrong, mostly in large kingdoms. Every fix can be switched off in `fab.fabledomfixes.cfg`.

- **Carried goods are kept.** The game deletes what a fabling is carrying whenever its task is cut off (hunger, sickness, a job change, a demolished destination). The load now goes back to where it came from, the fabling's last workplace, or the nearest store with room.
- **Deliveries do not overflow.** Marketeers and other fetchers no longer bring more than their store has room for, and a load that does not fit is returned instead of vanishing.
- **Marketplace slots can be emptied, and dismissed one by one.** Each slot's dropdown gets an Empty storage toggle at its right end, like the Granary's and the Town shop's. While it is on the marketeer stops restocking that good and the granary and stockpile workers haul it out, that good only, until you turn it off. And dismissing a marketeer (the X on their portrait, or the overview menu) now removes that marketeer's own slot, the first portrait for the first good and so on, where the game always removed the fourth. Changing a slot's good, or removing it, still deletes whatever the slot holds, so empty it first.
- **Phantom tenants.** A fabling whose record points at a house that is already full is rehoused on load instead of being counted in the population while holding no bed.
- **The global sickness debuff** applies as its tooltip says.
- **Discharged patients look again.** A patient who loses their bed while still sick (a doctor dismissed, the hospital closed) is sent back outside to find another hospital. The game leaves them standing inside with their treatment stalled, and the sickness kills them at 30 days with free beds next door.
- **Fall guard.** Fablings that fell through the world (they end up kilometres under the map, hauling goods by remote control) are put back on the ground.
- **More builders build faster.** Construction speed was one flat rate per site however many builders stood at it; each extra builder now adds half of what the previous one added.
- **Priority adds a construction spot** to a building that has only one, so a second laborer can fetch its materials. Prioritised sites also keep their materials and call laborers off cleanly (see "New since 0.5.1").
- **Fetching and hauling:** production workers pick the store that gives the most for the walk, and a laborer's smallest load is 3 (see "New since 0.5.1").
- **Saving:** the autosave waits for a placement to end (see "New since 0.5.1").
- **Letters** that ask for a building wait until it stands finished.
- **Boats.** Two late-game faults in how boats are driven by the pathfinding, found on a large water map.

**Late-game performance** (the parts that keep a 2,000-fabling kingdom playable):

- **Tree budget.** The game runs every fabling's behaviour tree every tick. The budget runs them in round-robin slices (`TreesPerTick`, 100), so each fabling still gets its turn, just not all of them every frame. In a fight the fighters go first.
- **Dormant unemployed fablings.** An unemployed fabling's whole simulation is its hunger counter. Away from the camera they go dormant: no walker, no collider, no rendering, fed at home on a sweep. A pool of them (`AmbientCount`, 30) stays awake around the camera so streets look lived in, and anything that needs a fabling (a job, sickness, selection) wakes it at once. `[Dormant] Enabled` turns this off.

## Fabledom Performance (optional)

Extra late-game speed, beyond what Fixes does. It works as soon as `FabledomPerformance.dll` is in `plugins` (leave the DLL out if you don't want it), and each part can be switched off in `fab.fabledomperformance.cfg`:

- **Walker ground check.** Every walking fabling casts a ray to the ground on every physics step; at 2,000 fablings that is about 10,000 raycasts a frame. The mod can space those checks out (`GroundCheckEverySteps`; the default of 1 keeps the game's every step), or turn them off so walkers follow the height of their path instead, with a little clipping on slopes (`GroundCheck`; the default, `Auto`, turns them off only above `AutoAbovePopulation`, 1,000 fablings).
- **Fast storage lookups.** The searches every hauler, head of household and shopkeeper runs across the town's stores are cached instead of recomputed each time.
- **Log quiet.** Known-harmless messages the game writes thousands of times are dropped before Unity formats them, and a repeated failed lookup is skipped.
- **A rest while paused.** Paused and untouched for 5 seconds, or with its window not in front, the game draws 10 frames a second instead of flat out, so the computer rests. The first key or mouse movement lifts it.

No gameplay changes. If you see a fabling floating or sunk on a hill, that is the ground check; set `GroundCheck = On` and `GroundCheckEverySteps = 1`.

## Fabledom Sickness (optional)

The game's daily sickness roll ignores population: once a day there is a 23% chance that exactly one fabling falls ill, whether the town has 100 fablings or 2,000. So one hospital is always enough, and a Kingdom usually has nobody sick at all. With this mod, sickness scales with population, so hospitals matter again. It also replaces the game's "Building a Hospital" letter with one that comes the first time anyone falls ill while you have no Hospital, in every game, with a 90-day, 10-nobility quest to build one (in tutorial games the letter alone, since the tutorial has its own step). A sick fabling who has waited 10 days for a bed raises a notice.

It works as soon as `FabledomSickness.dll` is in `plugins`. Leave the DLL out if you don't want it, or set `[Sickness] Enabled = false` in `fab.fabledomsickness.cfg` to keep the game's own roll. (The 0.5.1 page said it shipped switched off. It did not: it has always been on once installed.)

## Before you install

These mods were designed and tested by one person, on their own saves, over several long games. They have not been through every situation the game can produce, and the Fixes change things deep in the game's hauling, housing and simulation code. If something looks wrong, a fabling stuck, goods vanishing, an error in `BepInEx/LogOutput.log`, please set `[Logs] Details = true`, play until it happens again if you can, and report it at https://github.com/FatKatsDontKry/fabledom-mods/issues with the log attached and what you were doing. That is how it gets fixed.

**Removing the mods.** They keep their own data out of your save file where they can, and a save made with them loads without them.

## Installing

1. Install BepInEx 5 for Fabledom (the 64-bit x64 build), run the game once, and close it.
2. Copy `RoyalRepairs.dll` into `Fabledom/BepInEx/plugins/`. `FabledomPerformance.dll` and `FabledomSickness.dll` go in the same folder if you want them.
3. Start the game. The config files (`fab.fabledomfixes.cfg`, and one each for Performance and Sickness) are written in `BepInEx/config/` on the first run. To check they loaded, look near the top of `Fabledom/BepInEx/LogOutput.log` for a line beginning `Loading [Royal Repairs 0.6.1`.

**Updating** is step 2 again, over the old files; coming from 0.6.0 or earlier, delete `FabledomFixes.dll` as well. A saved config keeps its values; "New since 0.5.1" above says which lines to look at.

**Uninstalling** is deleting the DLLs you copied in (and their config files, if you like). See "Removing the mods" above for what happens to a save.

## What is in the zip

| File                       | What                                                                 |
| -------------------------- | -------------------------------------------------------------------- |
| `RoyalRepairs.dll`         | the bug fixes and the late-game performance work                     |
| `FabledomPerformance.dll`  | extra frame time for large kingdoms; works once installed            |
| `FabledomSickness.dll`     | sickness that scales with population; works once installed           |
| `README.md`                | this file                                                            |

## Config

`fab.fabledomfixes.cfg`:

- `[Fixes]`: one switch per fix (`KeepCarriedGoods`, `KeepOverflowingDeliveries`, `RehousePhantomTenants`, `GlobalSicknessDebuff`, `GuardFalls`, `MoreBuildersBuildFaster` with `ExtraBuilderShare`, `PriorityAddsConstructionSpots`, `PriorityKeepsMaterials`, `CleanPriorityCallOff`, `LaborersSmallestLoad`, `FetchNearestFullLoad`, `HoldAutosaveWhilePlacing`, `KeepEmptySavedPrefabs`, `LettersWaitForFinishedBuildings`, `PromisedInTooltip`, `MarketplaceEmptyToggles` with the four `MarketplaceEmptyToggle…` placement lines, `DischargedPatientsLookAgain`, `RelocateHouses`), and three log switches for a bug hunt, off: `VerboseCarryLog`, `VerboseOverflowLog`, `AuditSaves`.
- `[TreeBudget]`: `Enabled`, `TreesPerTick`, `BattleFighters` with its two tuning lines, `StatsEverySeconds` (a log line of what the budget is doing; 0 is none).
- `[Dormant]`: `Enabled`, `AmbientCount`, and the timings of sleeping and waking. Leave the timings unless you are tuning.
- `[Logs]`: `Details` (a line for each thing a fix does; off) and `ResourceLedger` (a slow bug-hunting tool; leave it off unless asked).

`fab.fabledomperformance.cfg`: `[Performance]`: `FastLookups`, `FixInfluenceAreaLookup`, `QuietPathfindingLog`, `MuteKnownSpam` with `MutedMessages`, `NoWarningStackTraces`, and the walker ground-check lines (on, off, or automatic above a population). `[Rest while paused]`: `Enabled`, `FramesPerSecond` (10), `AfterSeconds` (5). `[Logs]`: `Details`.

`fab.fabledomsickness.cfg`: `[Sickness]`: `Enabled`, `FablingsPerCasePerDay` (520: expected cases a day = population divided by this), `MaxCasesPerDay` (12), `GlobalSicknessMultiplier` (1.6), `WarnNoBed` with `WarnNoBedAfterDays` (10), and the log switches `LogDaily`, `LogWaiting` with `LogWaitingAfterDays`. `[Logs]`: `Details`.
