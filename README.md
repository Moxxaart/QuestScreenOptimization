# Quest Screen Optimization

Quest Screen Optimization reduces the delay when opening **Character → Tasks**.

In the vanilla game, opening the Tasks screen creates rows for the entire list at once, including rows outside the visible area. On profiles with a lot of quests, this can cause a noticeable pause when opening the screen, especially on older computers or if the game is installed on an HDD. Quest Screen Optimization creates only the visible rows and a small buffer at first, then loads the rest as you scroll. The screen keeps its familiar layout, and sorting applies to the full list. You can expand a quest and scroll away while keeping it selected. Just a basic optimization.

## Installation

1. Download the ZIP from the releases page. [GitHub Releases](https://github.com/Moxxaart/QuestScreenOptimization/releases)
2. Close the game and extract the ZIP into your **SPT 4.1.6** folder, merging the `BepInEx` folders.
3. Start the game and open **Character → Tasks**. The optimization turns on automatically if the list has at least 32 quests.

The mod runs on the client using the version of BepInEx bundled with SPT.

## Settings

If you have the BepInEx Configuration Manager installed, press **F12** and find **Quest Screen Optimization**. Change **General → Enabled** and reopen the Tasks screen. Changes apply the next time you open the Tasks screen, so a game restart isn't needed. You can also turn the optimization off at any time. While the game is closed, you can edit `BepInEx/config/com.moxxaart.questscreenoptimization.cfg`.

## Compatibility

- The game's built-in sorting is supported. Sorting was also tested with Task List Fixes 1.8.0. [Task List Fixes](https://github.com/DrakiaXYZ/SPT-TaskListFixes)
- If you have Hj's Task Search installed, open **F12 → TaskSearch → 1. General**, turn **Enabled** off, and reopen **Character → Tasks** for the optimization to take effect. This turns off that mod's search bar on the Tasks screen because it relies on the game's standard behavior. [Hj's Task Search](https://github.com/hjal-dev/Task-Search)

I tested the mod in solo play with Fika 2.4.6 installed. I haven't tested it with another player yet.

## Performance

I took these measurements when reopening the screen in the same session on build **4.1.6**, using a Developer profile with 555 quests on the Tasks screen. Task List Fixes wasn't installed, and TaskSearch was turned off. I measured from the start of the call to the screen's opening method to the end of that same frame.

Here are the measurements from my computer.

| Optimization | Time to end of frame | Quest rows created |
| --- | ---: | ---: |
| Off | 1.99 s | 555 of 555 |
| On | 74 ms | 13 of 555 |

The Tasks screen opened about 27 times faster, taking 96% less time compared to vanilla quest list rendering. I expect the effect may be smaller on a more powerful computer or when there are fewer quests in the list. You can test it yourself on a Developer profile.

## Build and credits

See the instructions for .NET SDK requirements, local game assembly references, and the archive layout. [Build instructions](docs/Build.md)

Created by Moxxaart. The mod is released under the [MIT License](LICENSE.md).

Feel free to build on this mod or reuse parts of it under the MIT License. You don’t need to ask me first. Please keep the applicable copyright and license notices. If you publish what you make, I’d appreciate a credit and a link back to this repository.

## AI-assisted development

I used generative AI to help write and revise the code and documentation.
