using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace MicPassthrough;

public enum Preset { RockBand, Dry, Stadium, Custom }

/// <summary>How much of the plugin runs, for tracking down crashes.</summary>
public enum RunMode { Full, DiagnosticsOnly, HookOnly }

/// <summary>One full set of effect parameters (FMOD units: dB, ms, Hz, %).</summary>
internal sealed class EffectParams
{
    public float HighpassHz;
    public float CompThresholdDb, CompRatio, CompAttackMs, CompReleaseMs, CompMakeupDb;
    public float EchoDelayMs, EchoFeedbackPct, EchoWetDb;
    public float ReverbDecayMs, ReverbPreDelayMs, ReverbWetDb, ReverbHighCutHz;

    /// <summary>This preset with the Star Power boost blended in (mix 0 = none, 1 = full).</summary>
    public EffectParams WithStarPower(Settings s, float mix)
    {
        var e = (EffectParams)MemberwiseClone();
        // Presets with echo or reverb switched off (-80 dB) start the boost from a quiet level.
        float echoBase = Math.Max(EchoWetDb, -24f), reverbBase = Math.Max(ReverbWetDb, -20f);
        e.EchoWetDb = Lerp(EchoWetDb, Math.Min(echoBase + s.StarPowerEchoBoostDb.Value, 10f), mix);
        e.EchoFeedbackPct = Lerp(EchoFeedbackPct, Math.Min(EchoFeedbackPct + s.StarPowerFeedbackBoostPct.Value, 70f), mix);
        e.ReverbWetDb = Lerp(ReverbWetDb, Math.Min(reverbBase + s.StarPowerReverbBoostDb.Value, 20f), mix);
        return e;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static EffectParams For(Preset p, Settings s) => p switch
    {
        Preset.Dry => new EffectParams
        {
            HighpassHz = 80,
            CompThresholdDb = -20, CompRatio = 2.5f, CompAttackMs = 5, CompReleaseMs = 100, CompMakeupDb = 3,
            EchoDelayMs = 100, EchoFeedbackPct = 0, EchoWetDb = -80,
            ReverbDecayMs = 800, ReverbPreDelayMs = 10, ReverbWetDb = -80, ReverbHighCutHz = 9000,
        },
        // Short slap-back plus a medium hall: the classic Rock Band vocal sound.
        Preset.RockBand => new EffectParams
        {
            HighpassHz = 100,
            CompThresholdDb = -22, CompRatio = 3, CompAttackMs = 3, CompReleaseMs = 80, CompMakeupDb = 5,
            EchoDelayMs = 120, EchoFeedbackPct = 12, EchoWetDb = -16,
            ReverbDecayMs = 1400, ReverbPreDelayMs = 20, ReverbWetDb = -10, ReverbHighCutHz = 9000,
        },
        Preset.Stadium => new EffectParams
        {
            HighpassHz = 120,
            CompThresholdDb = -24, CompRatio = 4, CompAttackMs = 3, CompReleaseMs = 100, CompMakeupDb = 6,
            EchoDelayMs = 230, EchoFeedbackPct = 25, EchoWetDb = -12,
            ReverbDecayMs = 3200, ReverbPreDelayMs = 50, ReverbWetDb = -7, ReverbHighCutHz = 7000,
        },
        _ => new EffectParams
        {
            HighpassHz = s.HighpassHz.Value,
            CompThresholdDb = s.CompThresholdDb.Value, CompRatio = s.CompRatio.Value,
            CompAttackMs = 3, CompReleaseMs = 80, CompMakeupDb = s.CompMakeupDb.Value,
            EchoDelayMs = s.EchoDelayMs.Value, EchoFeedbackPct = s.EchoFeedbackPct.Value, EchoWetDb = s.EchoWetDb.Value,
            ReverbDecayMs = s.ReverbDecayMs.Value, ReverbPreDelayMs = 20, ReverbWetDb = s.ReverbWetDb.Value,
            ReverbHighCutHz = 9000,
        },
    };
}

internal sealed class Settings
{
    public const float MaxVolume = 4f;
    public const int MinLatencyMs = 10, MaxLatencyMs = 200;
    public const float MinGateDb = -80f, MaxGateDb = -10f;

    public readonly ConfigEntry<bool> Enabled;
    public readonly ConfigEntry<float> Volume;
    public readonly ConfigEntry<Preset> Preset;
    public readonly ConfigEntry<int> LatencyMs;
    public readonly ConfigEntry<bool> FollowGameVolume;
    public readonly ConfigEntry<bool> Diagnostics;
    public readonly ConfigEntry<RunMode> Mode;
    public readonly ConfigEntry<string> ToggleKey, VolumeDownKey, VolumeUpKey, PresetKey, LatencyDownKey, LatencyUpKey;

    public readonly ConfigEntry<float> HighpassHz, CompThresholdDb, CompRatio, CompMakeupDb;
    public readonly ConfigEntry<float> EchoDelayMs, EchoFeedbackPct, EchoWetDb;
    public readonly ConfigEntry<float> ReverbDecayMs, ReverbWetDb;
    public readonly ConfigEntry<bool> StarPowerEnabled;
    public readonly ConfigEntry<bool> GateEnabled;
    public readonly ConfigEntry<float> GateThresholdDb, GateRangeDb, GateHoldMs, GateReleaseMs;
    public readonly ConfigEntry<string> GateDownKey, GateUpKey;
    public readonly ConfigEntry<float> StarPowerEchoBoostDb, StarPowerReverbBoostDb, StarPowerFeedbackBoostPct, StarPowerRampMs;

    /// <summary>
    /// Tags read by the optional Stage Tour Mod Settings mod (plain strings: no reference to it).
    /// PauseMenu: also offered in the in-song pause menu. Key: a key name, set by pressing the key.
    /// </summary>
    private const string PauseMenu = "ModSettings.PauseMenu", KeyTag = "ModSettings.Key";

    /// <summary>
    /// A description with menu tags: a display name (ConfigurationManagerAttributes, the community
    /// convention), and Mod Settings' string tags. Without those mods installed they do nothing.
    /// </summary>
    private static ConfigDescription D(string text, string name = null, AcceptableValueBase range = null, bool pause = false, float step = 0)
    {
        var tags = new List<object>();
        if (name != null) tags.Add(new ConfigurationManagerAttributes { DispName = name });
        if (pause) tags.Add(PauseMenu);
        if (step > 0) tags.Add("ModSettings.Step=" + step.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new ConfigDescription(text, range, tags.ToArray());
    }

    private static AcceptableValueRange<float> R(float min, float max) => new(min, max);

    private static ConfigDescription Key(string description, string name) =>
        new(description.Trim() + " Any keyboard key name (F5, Space, Numpad1...).", null,
            new ConfigurationManagerAttributes { DispName = name }, KeyTag);

    public Settings(ConfigFile cfg)
    {
        Enabled = cfg.Bind("General", "Enabled", true,
            D("Play your microphone back through the game while singing.", pause: true));
        Volume = cfg.Bind("General", "Volume", 1.8f,
            D("Passthrough volume (1 = mic level, above 1 boosts, up to 4). Adjust live with the volume hotkeys.",
                range: new AcceptableValueRange<float>(0f, MaxVolume), pause: true));
        Preset = cfg.Bind("General", "Preset", MicPassthrough.Preset.RockBand,
            D("Effect preset. RockBand: slap-back echo and hall reverb. Dry: no echo or reverb. Stadium: big echo and long reverb. Custom: use the [Custom] values.",
                pause: true));
        LatencyMs = cfg.Bind("General", "LatencyMs", 20,
            D("How far behind the mic playback runs, in ms. Lower sounds tighter; too low crackles. Adjust live with the latency hotkeys.",
                "Latency (ms)", new AcceptableValueRange<int>(MinLatencyMs, MaxLatencyMs), pause: true));
        FollowGameVolume = cfg.Bind("General", "FollowGameVolume", true,
            D("Route passthrough through the game's master bus, so the game's master volume setting also turns your voice up or down. Applies from the next song.",
                "Follow Game Volume"));
        ToggleKey = cfg.Bind("Hotkeys", "Toggle", "F5", Key("Turn passthrough on/off.", "On/Off"));
        VolumeDownKey = cfg.Bind("Hotkeys", "VolumeDown", "F6", Key("Passthrough volume down by 0.1.", "Volume Down"));
        VolumeUpKey = cfg.Bind("Hotkeys", "VolumeUp", "F7", Key("Passthrough volume up by 0.1.", "Volume Up"));
        PresetKey = cfg.Bind("Hotkeys", "NextPreset", "F8", Key("Cycle through the effect presets.", "Next Preset"));
        LatencyDownKey = cfg.Bind("Hotkeys", "LatencyDown", "F9", Key("Latency down by 5 ms. Go down until it crackles, then back up one step.", "Latency Down"));
        LatencyUpKey = cfg.Bind("Hotkeys", "LatencyUp", "F10", Key("Latency up by 5 ms.", "Latency Up"));
        Diagnostics = cfg.Bind("Debug", "Diagnostics", false, "Log the game's mic and FMOD state when a song starts.");
        Mode = cfg.Bind("Debug", "Mode", RunMode.Full,
            "Full: normal. DiagnosticsOnly: log the mic setup but play nothing. HookOnly: only confirm the gameplay hook runs. For tracking down crashes.");

        GateEnabled = cfg.Bind("NoiseGate", "Enabled", true, "Fade passthrough out when you're not singing, to cut room noise between phrases.");
        GateThresholdDb = cfg.Bind("NoiseGate", "ThresholdDb", -45f,
            D("Mic level that opens the gate (dBFS). Raise it if noise gets through, lower it if quiet singing gets cut. Adjust live with the gate hotkeys.",
                "Threshold (dB)", new AcceptableValueRange<float>(MinGateDb, MaxGateDb), pause: true));
        GateRangeDb = cfg.Bind("NoiseGate", "RangeDb", 40f, D("How much quieter it gets when closed (dB). 80 = silent.", "Range (dB)", R(0f, 80f), step: 1f));
        GateHoldMs = cfg.Bind("NoiseGate", "HoldMs", 200f, D("How long it stays open after you stop (ms), so word endings aren't cut.", "Hold (ms)", R(0f, 1000f), step: 10f));
        GateReleaseMs = cfg.Bind("NoiseGate", "ReleaseMs", 150f, D("How long it takes to fade out once closing (ms).", "Release (ms)", R(10f, 2000f), step: 10f));
        GateDownKey = cfg.Bind("Hotkeys", "GateDown", "F11", Key("Noise gate threshold down by 3 dB: lets quieter singing through.", "Noise Gate Down"));
        GateUpKey = cfg.Bind("Hotkeys", "GateUp", "F12", Key("Noise gate threshold up by 3 dB: cuts more noise. The message also shows your mic's current level.", "Noise Gate Up"));
        StarPowerEnabled = cfg.Bind("StarPower", "Enabled", true, "Swell the echo and reverb while Star Power is active, like Overdrive vocals in Rock Band.");
        StarPowerEchoBoostDb = cfg.Bind("StarPower", "EchoBoostDb", 8f, D("How much louder the echo gets (dB).", "Echo Boost (dB)", R(0f, 20f), step: 1f));
        StarPowerReverbBoostDb = cfg.Bind("StarPower", "ReverbBoostDb", 5f, D("How much louder the reverb gets (dB).", "Reverb Boost (dB)", R(0f, 20f), step: 1f));
        StarPowerFeedbackBoostPct = cfg.Bind("StarPower", "EchoFeedbackBoostPercent", 15f, D("Extra echo repeats (feedback %, added).", "Echo Repeats Boost (%)", R(0f, 50f), step: 1f));
        StarPowerRampMs = cfg.Bind("StarPower", "RampMs", 250f, D("How long the swell takes to fade in and out (ms).", "Fade (ms)", R(0f, 2000f), step: 50f));

        HighpassHz = cfg.Bind("Custom", "HighpassHz", 100f, D("Cut rumble below this frequency (Hz).", "Low Cut (Hz)", R(20f, 500f), step: 10f));
        CompThresholdDb = cfg.Bind("Custom", "CompressorThresholdDb", -22f, D("Compressor threshold (dB, -60 to 0).", "Compressor Threshold (dB)", R(-60f, 0f), step: 1f));
        CompRatio = cfg.Bind("Custom", "CompressorRatio", 3f, D("Compressor ratio (1 to 50).", "Compressor Ratio", R(1f, 50f), step: 0.5f));
        CompMakeupDb = cfg.Bind("Custom", "CompressorMakeupDb", 5f, D("Compressor makeup gain (dB, -30 to 30).", "Compressor Makeup (dB)", R(-30f, 30f), step: 1f));
        EchoDelayMs = cfg.Bind("Custom", "EchoDelayMs", 120f, D("Echo delay (ms).", "Echo Delay (ms)", R(10f, 1000f), step: 10f));
        EchoFeedbackPct = cfg.Bind("Custom", "EchoFeedbackPercent", 12f, D("Echo feedback (0 to 100).", "Echo Repeats (%)", R(0f, 100f), step: 1f));
        EchoWetDb = cfg.Bind("Custom", "EchoWetDb", -16f, D("Echo level (dB, -80 = off).", "Echo Level (dB)", R(-80f, 10f), step: 1f));
        ReverbDecayMs = cfg.Bind("Custom", "ReverbDecayMs", 1400f, D("Reverb decay time (ms, 100 to 20000).", "Reverb Decay (ms)", R(100f, 20000f), step: 100f));
        ReverbWetDb = cfg.Bind("Custom", "ReverbWetDb", -10f, D("Reverb level (dB, -80 = off).", "Reverb Level (dB)", R(-80f, 20f), step: 1f));
    }
}

/// <summary>
/// The BepInEx.ConfigurationManager convention for display hints on a setting, copied here (only
/// the fields used); config UIs such as Stage Tour Mod Settings find it by type name.
/// </summary>
internal sealed class ConfigurationManagerAttributes
{
    public string DispName;
}
