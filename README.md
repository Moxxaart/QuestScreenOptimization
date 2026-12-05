# Quest Screen Optimization

Quest Screen Optimization reduces the pause when opening **Character → Tasks** in SPT. The game creates quest rows for the visible part of the list and a small buffer, then loads the rest as you scroll. The screen keeps its familiar layout, and sorting still applies to the full list. You can open quest details and scroll away with a quest selected.

## Install

1. Download the ZIP from [GitHub Releases](https://github.com/Moxxaart/QuestScreenOptimization/releases).
2. Close the game and extract the ZIP into your **SPT 4.1.6** folder. Merge the included `BepInEx` folder.
3. Launch the game and open **Character → Tasks**. The optimization activates automatically for lists with at least 32 quests.

The mod runs on the client using BepInEx bundled with SPT.

## Settings

If you use the BepInEx Configuration Manager, press **F12** and search for **Quest Screen Optimization**. Toggle **General → Enabled** and reopen the Tasks screen to apply the change. You can also edit `BepInEx/config/com.moxxaart.questscreenoptimization.cfg` while the game is closed.

## Compatibility

- The mod works with SPT's built-in sorting. Sorting was also tested with [Task List Fixes 1.8.0](https://github.com/DrakiaXYZ/SPT-TaskListFixes).
- If you use [Hj's Task Search](https://github.com/hjal-dev/Task-Search), open **F12 → TaskSearch → 1. General**, turn **Enabled** off, then reopen **Character → Tasks** to apply the optimization.
- Tested in solo play with Fika 2.4.6 installed. Regular co-op with another player and headless sessions are untested.

## Performance

Repeat openings in the same SPT 4.1.6 session on a Develop profile with 555 quests. Task List Fixes was absent and TaskSearch was disabled. Times run from the start of the Tasks screen's opening method to the end of that frame.

| Optimization | Time to end of frame | Quest rows initialized |
| --- | ---: | ---: |
| Off | 1.99 s | 555 of 555 |
| On | 74 ms | 13 of 555 |

## Build and credits

See the [build instructions](docs/Build.md) for the .NET SDK, local SPT references, and archive layout.

Created by Moxxaart and released under the [MIT License](LICENSE.md).

## AI-assisted development

I used generative AI to help write and revise the code and documentation.
