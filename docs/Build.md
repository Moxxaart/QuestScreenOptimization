# Build Quest Screen Optimization

Use the .NET 10 SDK. Build against a local SPT installation of the version you want to target. Run these commands from the repository root in PowerShell.

## SPT 5.0.0

Launch the SPT 5.0.0 client once so BepInEx can generate the IL2CPP reference assemblies in `BepInEx/interop`.

```powershell
$sptPath = 'D:\Games\SPT-5.0.0'
dotnet build .\SPT5\QuestScreenOptimization.csproj -c Release "-p:SPTPath=$sptPath"
```

The build produces `SPT5/bin/Release/net10.0/QuestScreenOptimization.dll`.

## SPT 4.1.6

```powershell
$sptPath = 'D:\Games\SPT-4.1.6'
dotnet build .\QuestScreenOptimization.csproj -c Release "-p:SPTPath=$sptPath"
```

The build produces `bin/Release/netstandard2.1/QuestScreenOptimization.dll`.

## Release ZIP

Package the DLL for the intended SPT version together with the license. Name the ZIP with both versions, for example `QuestScreenOptimization-1.0.0-SPT-5.0.0.zip`.

```text
BepInEx/plugins/QuestScreenOptimization/QuestScreenOptimization.dll
BepInEx/plugins/QuestScreenOptimization/LICENSE.md
```
