# Build Quest Screen Optimization

Use the .NET 10 SDK and a local SPT 4.1.6 installation. From the repository root, set the path to your SPT folder in PowerShell and build the plugin.

```powershell
$sptPath = 'D:\Games\SPT'
dotnet build .\QuestScreenOptimization.csproj -c Release "-p:SPTPath=$sptPath"
```

The build produces `bin/Release/netstandard2.1/QuestScreenOptimization.dll`. The project resolves the game and BepInEx references from the supplied SPT folder.

The release ZIP contains these two files. Extract it from the SPT root.

```text
BepInEx/plugins/QuestScreenOptimization/QuestScreenOptimization.dll
BepInEx/plugins/QuestScreenOptimization/LICENSE.md
```
