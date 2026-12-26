# SPTMark

SPT 5.0.0 (BepInEx IL2CPP) client plugin for displaying colored dot markers above players.

Version: `1.0.0`  
GUID: `com.zombieghost.sptmark`

## Features

- Uses larger red enemy dots and green teammate dots, positioned above the projected head.
- Screen-space dots and distance labels update every frame and track players through scopes.
- An optional line-of-sight setting hides both markers and distance labels when terrain, walls, or foliage block every body-part raycast.
- F12 settings independently control enemy markers, teammate markers, distance labels, line of sight, dot size, and distance-text size.
- Supports Fika co-op: remote human players in Fika's shared group are treated as teammates, while AI bots in that group are not.
- Outside Fika, uses the in-game squad `GroupId` to identify teammates. Players without the same non-empty group ID are treated as enemies.

## Install

Copy `SPTMark.dll` to:

```text
<SPT folder>\BepInEx\plugins\SPTMark\
```

Launch SPT, then configure the toggles and independent marker/distance size sliders in the BepInEx Configuration Manager (F12).

## Build

Requires the .NET 10 SDK and an SPT 5.0.0 installation with its BepInXDX/Il2CppInterop assemblies.

```powershell
dotnet build -c Release -p:EftGameDir="D:\Escape From Tarkov SPT 5.0.0"
```

The build copies the plugin DLL into the installation's `BepInEx\plugins\SPTMark` folder when the game path exists.
