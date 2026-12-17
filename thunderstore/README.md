# Mic Passthrough

Hear yourself through the game while you sing, like mic passthrough in Rock Band. Your microphone plays back in game with vocal effects: high-pass, compressor, slap-back echo and reverb, a noise gate between phrases, and an echo/reverb swell during Star Power.

Works in normal songs and Karaoke. Pitch scoring and the game's own mic handling are left alone.

## Install

With r2modman or the Thunderstore app: install, then launch the game through the mod manager.

Manually: install BepInEx 6 IL2CPP (bleeding edge), then put `StageTour.MicPassthrough.dll` in `BepInEx/plugins/MicPassthrough/`.

**Platforms:** tested on the native Linux build and on the Windows build through Proton. Native Windows should behave the same; reports are welcome on [GitHub](https://github.com/sky0matic/StageTour-MicPassthrough/issues).

## Hotkeys (during a vocals song)

| Key | Action |
|---|---|
| F5 | Passthrough on/off |
| F6 / F7 | Volume down / up |
| F8 | Next preset (Rock Band, Dry, Stadium, Custom) |
| F9 / F10 | Latency down / up by 5 ms: go down until it crackles, then back up one step |
| F11 / F12 | Noise gate threshold down / up by 3 dB (the message shows your mic's level) |

Every key can be changed.

## Settings

`BepInEx/config/community.stagetour.micpassthrough.cfg`, applied live mid-song.

With [Mod Settings](https://thunderstore.io/c/stage-tour/p/sky0matic/ModSettings/) installed (optional), all of them are in the main menu's **Mods** screen, with hotkeys set by pressing the key, and the main ones in the pause menu. Mic Passthrough doesn't need it.

- If you hear crackling, raise Latency. If your voice feels late, lower it.
- If room noise gets through between phrases, raise the noise gate threshold; if quiet singing gets cut, lower it. The log (`BepInEx/LogOutput.log`) shows your mic's quiet and loud levels after each song.

## Notes

- Play offline with mods. This mod only adds sound, but mods in online modes may break the game's terms.
- Source, full documentation and issues: [GitHub](https://github.com/sky0matic/StageTour-MicPassthrough). MIT license.

## Built with AI

This mod was built with AI assistance (Claude, through Claude Code): a human developer directed the work and tested every build in game; the AI wrote the code and documentation. It has been tested in play on one Linux PC (native build), not reviewed line by line by an experienced modder, and is provided as is. Details: [AI-DISCLAIMER.md](https://github.com/sky0matic/StageTour-MicPassthrough/blob/main/AI-DISCLAIMER.md).
