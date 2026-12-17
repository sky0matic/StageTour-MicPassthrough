# Research notes

## Game

- Native Linux build, Unity IL2CPP (`GameAssembly.so`), FMOD Studio audio (`libfmodstudio.so`, `.bank` files), Epic Online Services.
- Game code namespaces: `RebirthClient.*` (assemblies `Assembly-CSharp`, `RebirthClient.Common`, `RebirthClient.Scenes`, `RebirthClient.Venues`).

## Mic and vocals (from global-metadata.dat strings)

- Mic capture: Voxler (third-party) `Assets/ThirdParty/Voxler/Runtime/Scripts/MicrophoneFmod.cs`, also `Microphone.cs`. Uses FMOD recording (`getRecordPosition`). Interop: `Voxler.dll`.
- `Assets/Common/Scripts/Audio/MicrophoneHelper.cs`, `IMicrophoneDataProvider.cs` (`GetMicrophoneData`)
- `Assets/Common/Scripts/Players/MicrophoneSettings.cs`, `MicrophoneUtils.cs`, `LocalMicrophoneLimit.cs`
- Gameplay: `Assets/Scenes/Gameplay/Scripts/Controllers/VocalsController.cs`, `CreateVocalsEngine`
- Settings: `MicrophoneVolume`, `MicrophoneInputLatency`, `NormalisedMicrophoneSensitivity`, `UpdateRecordingDeviceIndex`
- Vocal stem: `MuteVocalStem`, `VocalStemVolume`, `IsVocalStem`
- Per-player: `IsMicrophoneInUseByThisPlayer`, `IsMicrophoneInUseByAnotherPlayer`, `IsMicrophoneDisconnected`
- No built-in mic monitoring/passthrough setting found.

## Hooks known to work (from other mods)

- `RebirthClient.Gameplay.GameplayManager`: `Awake`, `SpawnPlayers`, `Update`, `FinishSong`, `OnPlayerFailed`
- Avoid hooking methods with struct parameters/returns via Harmony (crashes); use native detours for those.

## Reference mods

- https://github.com/ray-ray123/CSL-Custom-Song-Loader (BepInEx 6, uses the game's FMOD for audio)
- https://github.com/MineMan21/stagetour-coop-tour-mode (BepInEx 6, Linux setup, HOOKS.md crash list)
- https://github.com/swiiftex/StageTourCustomSongs, https://github.com/swiiftex/YALCYStageTourLink (MelonLoader)
