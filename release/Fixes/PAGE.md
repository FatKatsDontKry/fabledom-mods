# Page text (GitHub release / Nexus description)

**Fabledom Fixes** (Fixes 0.6.0, with the optional Performance 0.5.0 and Sickness 0.1.1)

Three mods in one download, each its own DLL with its own config, so you can run any of them alone. **Fixes** repairs things the base game gets wrong, mostly in large kingdoms: carried goods deleted when a task is cut off, deliveries that overflow a full store, phantom tenants who count toward the population while holding no bed, the global sickness debuff that never applied, fablings fallen through the world, sick fablings left standing in a hospital after losing their bed, houses that could not be moved after a load, and the Marketplace, whose slots can now be emptied one at a time and whose marketeers can be dismissed without losing the wrong good. It also brings the late-game performance work that keeps a 2,000-fabling kingdom playable: behaviour trees in round-robin slices, and unemployed fablings dormant away from the camera. **Performance** adds more frame time for large kingdoms and rests the computer while the game is paused. **Sickness** makes sickness scale with population, so hospitals matter.

**New since 0.5.1:** the autosave waits while a building is on the mouse (no more grey ghosts after a load); roads built since the last load no longer vanish; prioritised sites keep their materials and call laborers off cleanly; laborers no longer cross the town for a single plank; production workers fetch from the store that gives the most for the walk; letters that ask for a building wait until it is finished; the kingdom's count of a resource no longer drifts from what is in the stores; the top bar says how much of a resource is free; fighters decide first in a fight; the game rests at 10 frames a second while paused and untouched; and a quieter log. Four of these change how the game plays and each has its own switch: the README's "New since 0.5.1" lists them, with the defaults that changed.

**Letters is no longer in this download.** If you have `FabledomLetters.dll` from 0.5.1, it still works beside these three; keep it or delete it.

Works on existing saves. Designed and play-tested by one person; the code is written with Claude, Anthropic's AI, in Claude Code. Please report anything odd at https://github.com/FatKatsDontKry/fabledom-mods/issues with your `BepInEx/LogOutput.log` attached (set `[Logs] Details = true` first if you can).

**Requires** BepInEx 5 (x64, 5.4.x). **Install:** unzip into `Fabledom/BepInEx/plugins/`. Full instructions, what every config line does, and known things are in the README inside the zip.

**Download:** `Fabledom-Fixes-0.6.0.zip`
