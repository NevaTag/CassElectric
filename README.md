# CASS'S PROTOTYPE

Unity scooter prototype — open-world map, multiplayer rooms/chat/voice (Photon), cash + police loop, scooter customisation, and full HUD customisation.

**Engine:** Unity `6000.3.27f1` · URP · Input System (new)

## Open the project

1. Open this folder in Unity `6000.3.27f1`.
2. Open `Assets/Scenes/SampleScene.unity`.
3. Press Play.

The official WebGL build output goes in `WEB/` (ignored — deployed separately from the web repos).

## Controls

| Input | Action |
|---|---|
| `E` | Mount / dismount scooter |
| `W A S D` | Ride / steer |
| `Shift + W` | Wheelie (hold `W` after lifting to keep it up) |
| `S` | Drop front wheel |
| `1`–`4` | Tricks (`4` = handlebar stand) |
| `V` | Toggle first / third person |
| `ALT` | Free mouse cursor for chat / rooms / UI |
| `ESC` | Pause menu |
| `F1` | Toggle whole HUD on / off |
| `Enter` | Send chat message |

## Features

- **Riding + tricks** — speed/accel/brake sliders, wheelie multiplier (caps 2.0x / 2.2x / 2.5x), loop crash at 112°, hard wall crash at 6 m/s.
- **Cash loop** — payout scales linearly $0.50/s at 10 km/h to $3.00/s at 100 km/h × live trick multiplier. Crashes cut the multiplier.
- **Police** — Off / Easy / Medium / Hard. Detect at 50 m, chase above 45 km/h, 3 s to remount or −$1,000.
- **Map** — full road network with widened roads, long straight highway + viaduct + hairpin, bumpy offroad hills, and a live minimap.
- **Day / lighting / weather** — Day, Winter, Night modes with persisted settings.
- **Multiplayer** — Photon rooms, chat panel, voice toggle; player rig with first/third-person camera.
- **Scooter customisation** — colour (R/G/B), metallic, persisted.
- **Pause menu** — Settings (drive, screen, sound, police, GUI), Controls, Quit; credits / update log sidebar; every setting persists via `PlayerPrefs`.
- **HUD customisation** — `HIDE GUI` button on the HUD and in pause Settings; `CUSTOMISE GUI` panel lets you show/hide, resize (50–150%) and nudge X/Y every HUD element, with per-row reset and reset all. `F1` toggles the HUD.
- **Loading screen** + saved settings restore.

## Project layout

```
Assets/
  Scripts/        gameplay + UI runtime scripts
  Editor/         scene setup + batch smoke tests (CassPrototype.EditorTools.*)
  Scenes/         SampleScene.unity (+ legacy CassPrototype / Loading)
  Meshes/         generated road / map / prop meshes
  Materials/      URP materials
  Models/         scooter, player, map source models
  textures/       materials + texture maps
  PlayFabSDK/     PlayFab SDK
  Photon/         Photon PUN + Voice
  Settings/       URP assets + volume profile
  Skybox's/       skyboxes
Packages/         Unity package manifest + lock
ProjectSettings/  Unity project settings
```

## Batch tools

Run headless from the project root:

```powershell
Unity.exe -batchmode -projectPath . -executeMethod CassPrototype.EditorTools.CassSampleScenePort.UpgradeScene -logFile upgrade.log
Unity.exe -batchmode -projectPath . -executeMethod CassPrototype.EditorTools.CassPlaySmokeTest.Run -logFile smoke.log
```

`UpgradeScene` rebuilds the HUD/pause/UI/network/lighting wiring on `SampleScene.unity`.
`CassPlaySmokeTest.Run` runs the full play-mode smoke suite and logs `[SMOKE] DONE failures=N`.
