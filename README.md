# Quest Screen Optimization

Quest Screen Optimization reduces the delay when opening **Character → Tasks**.

In the vanilla game, opening the Tasks screen creates rows for the entire list at once, including rows outside the visible area. On profiles with a lot of quests, this can cause a noticeable pause when opening the screen, especially on older computers or if the game is installed on an HDD. Quest Screen Optimization creates only the visible rows and a small buffer at first, then loads the rest as you scroll. The screen keeps its familiar layout, and sorting applies to the full list. You can expand a quest and scroll away while keeping it selected. Just a basic optimization.

## Installation

1. Download the ZIP for your SPT version. Use **1.0.0** for **SPT 5.0.0** or **0.1.1** for **SPT 4.1.6**. [GitHub Releases](https://github.com/Moxxaart/QuestScreenOptimization/releases)
2. Close the game and extract the ZIP into the matching SPT folder, merging the `BepInEx` folders.
3. Start the game and open **Character → Tasks**. The optimization turns on automatically if the list has at least 32 quests.

The mod runs on the client using the version of BepInEx bundled with SPT.

## Settings

If you have the BepInEx Configuration Manager installed, press **F1** on SPT 5.0.0 or **F12** on SPT 4.1.6 and find **Quest Screen Optimization**. Change **General → Enabled** and reopen the Tasks screen. Changes apply the next time you open the Tasks screen, so a game restart isn't needed. You can also turn the optimization off at any time. While the game is closed, you can edit `BepInEx/config/com.moxxaart.questscreenoptimization.cfg`.

## Compatibility

- On **SPT 5.0.0**, the mod optimizes the scrollable task lists outside raids and keeps the game's search and sorting. It reuses quest rows to reduce stutter when dragging the scrollbar through long lists.
- On **SPT 4.1.6**, the game's built-in sorting is supported. Sorting was also tested with Task List Fixes 1.8.0. [Task List Fixes](https://github.com/DrakiaXYZ/SPT-TaskListFixes)
- On **SPT 4.1.6**, if you have Hj's Task Search installed, open **F12 → TaskSearch → 1. General**, turn **Enabled** off, and reopen **Character → Tasks** for the optimization to take effect. This turns off that mod's search bar on the Tasks screen because it relies on the game's standard behavior. [Hj's Task Search](https://github.com/hjal-dev/Task-Search)

I tested the 4.1.6 build in solo play with Fika 2.4.6 installed. The 5.0.0 build was tested in solo play.

## Performance

I measured from the start of the screen-opening method to the end of the same frame on Developer profiles. These are repeat openings on my computer.

| SPT | Optimization | Time to end of frame | Quest rows created |
| --- | --- | ---: | ---: |
| 5.0.0 | Off | 3.76 s | 465 of 465 |
| 5.0.0 | On | 114 ms | 12 of 465 |
| 4.1.6 | Off | 1.99 s | 555 of 555 |
| 4.1.6 | On | 74 ms | 13 of 555 |

On SPT 5.0.0, the first optimized opening took 248 ms. In a fast-scroll test, the mod reused rows 1,176 times and created 4 more. Task List Fixes and Hj's Task Search were disabled or absent in these measurements. Results vary with the computer and the number of quests.

## Build and credits

See the instructions for .NET SDK requirements, local game assembly references, and the archive layout. [Build instructions](docs/Build.md)

Created by Moxxaart. The mod is released under the [MIT License](LICENSE.md).

Feel free to build on this mod or reuse parts of it under the MIT License. You don’t need to ask me first. Please keep the applicable copyright and license notices. If you publish what you make, I’d appreciate a credit and a link back to this repository.

## AI-assisted development

I used generative AI to help write and revise the code and documentation.
