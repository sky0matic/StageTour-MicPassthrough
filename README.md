# Stage Tour Mic Passthrough

A BepInEx mod for **STAGE TOUR** (RedOctane, 2026) that plays your microphone back in-game while you sing, with Rock Band-style vocal effects (gate, EQ, compressor, slap-back echo, reverb).

Hear yourself through the game while you sing, like mic passthrough in Rock Band.

Status: v0.1.1 works in game (normal songs and Karaoke), including the Star Power swell, on-screen hotkey messages and master-volume following. The noise gate still needs its default threshold tuned.

## Built with AI

This mod was built with AI assistance (Claude, through Claude Code): a human developer directed the work and tested every build in game; the AI wrote the code and documentation. It has been tested in play on one Linux PC, not reviewed line by line by an experienced modder, and is provided as is. See [AI-DISCLAIMER.md](AI-DISCLAIMER.md) for details.

## Layout

| Path | What |
|---|---|
| `src/` | Plugin source (C#, BepInEx 6 IL2CPP) |
| `scripts/deploy.sh` | Builds the plugin and copies it into `BepInEx/plugins/MicPassthrough/` |
| `scripts/install-bepinex.sh` | Installs BepInEx be.793 into the game folder |
| `scripts/uninstall-bepinex.sh` | Removes BepInEx and all plugins from the game folder |
| `scripts/package.sh` | Builds the Thunderstore zip into `dist/` |
| `thunderstore/` | Thunderstore manifest, icon and player README |
| `vendor/` | Pinned downloads, not in git: BepInEx be.793 linux-x64 zip, Microsoft's `dotnet-install.sh` (see Setup) |
| `docs/` | Research notes |
| `AI-DISCLAIMER.md` | How this mod was built with AI, and what that means for you |

## Install (players)

From [Thunderstore](https://thunderstore.io/c/stage-tour/) with r2modman or the Thunderstore app, or manually: put `StageTour.MicPassthrough.dll` in `BepInEx/plugins/MicPassthrough/`. Needs BepInEx 6 IL2CPP (bleeding edge). Tested on the native Linux build and on the Windows build through Proton (with r2modman).

## Setup (native Linux build, for development)

1. Download [BepInEx-Unity.IL2CPP-linux-x64-6.0.0-be.793+dbc82f0.zip](https://builds.bepinex.dev/projects/bepinex_be) and [dotnet-install.sh](https://dot.net/v1/dotnet-install.sh) into `vendor/`, then `scripts/install-bepinex.sh`
2. Steam → STAGE TOUR → Properties:
   - Compatibility: force **Steam Linux Runtime**
   - Launch options: `./run_bepinex.sh %command%`
3. Launch once to generate `BepInEx/interop/`, then quit.
4. .NET 8 SDK (to build): `bash vendor/dotnet-install.sh --channel 8.0 --install-dir ~/.dotnet`

## Build and install

`scripts/deploy.sh`, then launch the game through Steam and sing a song.

## Settings

`BepInEx/config/community.stagetour.micpassthrough.cfg` in the game folder, created on first launch. Saving the file applies changes live, mid-song. Changes from hotkeys or an in-game settings screen apply immediately (through BepInEx's `SettingChanged`), without the "settings reloaded" message.

With [Stage Tour Mod Settings](https://github.com/sky0matic/StageTour-ModSettings) installed (optional), all of these are also in the main menu's **Mods** screen (hotkeys are set by pressing the key), and Enabled, Volume, Preset, LatencyMs and the noise gate threshold in the pause menu's **Mods** list.

Hotkeys during a vocals song (also in the pause menu; rebindable to any keyboard key under `[Hotkeys]`, by Input System key name such as `F5`, `Space`, `Numpad1`):

| Key | Action |
|---|---|
| F5 | Passthrough on/off |
| F6 / F7 | Volume down / up by 0.1 |
| F8 | Next preset |
| F9 / F10 | Latency down / up by 5 ms (lower until it crackles, then back up one step) |
| F11 / F12 | Noise gate threshold down / up by 3 dB (the message shows your mic's current level) |

Each hotkey shows a short message at the top of the screen, in the game's font.


- `Enabled`, `Volume` (0-4, default 1.8), `LatencyMs` (how far behind your voice plays; lower is tighter, too low crackles)
- `Preset`: `RockBand` (slap-back echo + hall reverb), `Dry`, `Stadium`, or `Custom` (uses the `[Custom]` values)
- `FollowGameVolume` (default on): passthrough runs through the game's master bus, so the game's master volume setting applies to your voice too
- `[NoiseGate]`: fades passthrough out between phrases to cut room noise. `ThresholdDb` (default -45), `RangeDb` (how much quieter when closed), `HoldMs`, `ReleaseMs`. The log reports your mic's quiet and loud levels at the end of each song, to help pick a threshold
- `[StarPower]`: while Star Power is active, the echo and reverb swell in (`EchoBoostDb`, `ReverbBoostDb`, `EchoFeedbackBoostPercent`, `RampMs`), like Overdrive vocals in Rock Band. `Enabled = false` to turn off
- `Diagnostics`: logs the game's mic and FMOD setup to `BepInEx/LogOutput.log` when a song starts

## How it works

The game records the mic with FMOD (Voxler `MicrophoneFmod`). On each `VocalsController.GameplayUpdate`, the plugin plays that record buffer on its own FMOD channel a few ms behind the record cursor, through high-pass, compressor, echo and reverb effects on its own channel group, nudging playback speed to keep in sync. It goes silent while the game's pause flag is set, and a watchdog pauses it if gameplay stops updating (loading, results). The game's own mic channel and pitch scoring are left alone.

## Latency

Rough budget at defaults: mic capture through PipeWire (~21 ms at quantum 1024) + `LatencyMs` (default 20; 15 works on a 60+ fps PC, 10 crackles) + FMOD mixer (480 x 4, ~40 ms, set by the game) + PipeWire output (~21 ms). The effects add none.

- Tune `LatencyMs` with F9/F10 per PC if needed; no system changes required.
- Ask PipeWire for smaller buffers for the game only, in the Steam launch options: `PULSE_LATENCY_MSEC=10 ./run_bepinex.sh %command%` (native build only; under Proton it made things worse).
- Under Proton (r2modman), Wine asks PipeWire for 1024-sample blocks (~21 ms) on both the mic and the output. Lowering PipeWire's block size while the game runs helps and didn't crackle on the test PC: `pw-metadata -n settings 0 clock.force-quantum 256` (undo with `0`). To do it automatically, save this as a script and use `/path/to/script %command%` as launch options:

```bash
#!/usr/bin/env bash
trap 'pw-metadata -n settings 0 clock.force-quantum 0 >/dev/null 2>&1' EXIT
pw-metadata -n settings 0 clock.force-quantum 256 >/dev/null 2>&1
"$@"
```

## Notes

- BepInEx itself has to live in the game folder; the pinned installer zip stays out of git.
- Windows: the FMOD library is loaded as `fmodstudio.dll` (tested through Proton).
- `UnityLogListening = false` in `BepInEx.cfg` is required, or the game crashes at boot (BepInEx/BepInEx#474).
- Play offline with mods. Mic Passthrough only adds sound and doesn't touch scoring, but mods in online modes may break the game's terms.

## License

MIT, see [LICENSE](LICENSE).
