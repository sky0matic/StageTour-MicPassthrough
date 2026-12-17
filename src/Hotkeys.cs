using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace MicPassthrough;

/// <summary>
/// Live controls while singing: keyboard hotkeys, plus reloading the config file when it's edited
/// outside the game (changes made in game arrive through ConfigFile.SettingChanged instead).
/// Polled from the gameplay hook (main thread), which also runs while the game is paused.
/// </summary>
internal static class Hotkeys
{
    private const float VolumeStep = 0.1f;
    private const int LatencyStep = 5;
    private const float GateStep = 3f;

    private static readonly Dictionary<string, Func<Keyboard, KeyControl>> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["F1"] = k => k.f1Key, ["F2"] = k => k.f2Key, ["F3"] = k => k.f3Key, ["F4"] = k => k.f4Key,
        ["F5"] = k => k.f5Key, ["F6"] = k => k.f6Key, ["F7"] = k => k.f7Key, ["F8"] = k => k.f8Key,
        ["F9"] = k => k.f9Key, ["F10"] = k => k.f10Key, ["F11"] = k => k.f11Key, ["F12"] = k => k.f12Key,
    };

    private static DateTime _configStamp;
    private static float _nextConfigCheck;
    private static int _keyErrors;
    private static float _now;

    /// <summary>Returns true when settings changed and should be applied to running passthroughs.</summary>
    public static bool Poll(ConfigFile config, Settings s, float now)
    {
        _now = now;
        bool changed = PollConfigFile(config, now);
        // The game's input system can swap or re-register the keyboard mid-song (seen in Quick Play),
        // which makes a read fail once. Never give up: skip this frame and read it fresh next frame.
        try { changed |= PollKeys(config, s); }
        catch (Exception e)
        {
            _keyErrors++;
            if (_keyErrors == 1) Plugin.Logger.LogWarning($"Keyboard read failed, retrying every frame: {e}");
            else if (_keyErrors % 600 == 0) Plugin.Logger.LogWarning($"Keyboard read failed {_keyErrors} times: {e.Message}");
        }
        return changed;
    }

    private static bool PollKeys(ConfigFile config, Settings s)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !kb.added) return false;

        if (Pressed(kb, s.ToggleKey.Value))
        {
            s.Enabled.Value = !s.Enabled.Value;
            Saved(config, $"Passthrough {(s.Enabled.Value ? "on" : "off")}");
            return true;
        }
        if (Pressed(kb, s.VolumeDownKey.Value) || Pressed(kb, s.VolumeUpKey.Value))
        {
            float dir = Pressed(kb, s.VolumeUpKey.Value) ? 1 : -1;
            s.Volume.Value = (float)Math.Round(Math.Clamp(s.Volume.Value + dir * VolumeStep, 0f, Settings.MaxVolume), 2);
            Saved(config, $"Volume {s.Volume.Value:0.0}");
            return true;
        }
        if (Pressed(kb, s.LatencyDownKey.Value) || Pressed(kb, s.LatencyUpKey.Value))
        {
            int dir = Pressed(kb, s.LatencyUpKey.Value) ? 1 : -1;
            s.LatencyMs.Value = Math.Clamp(s.LatencyMs.Value + dir * LatencyStep, Settings.MinLatencyMs, Settings.MaxLatencyMs);
            Saved(config, $"Latency {s.LatencyMs.Value} ms");
            return true;
        }
        if (Pressed(kb, s.GateDownKey.Value) || Pressed(kb, s.GateUpKey.Value))
        {
            float dir = Pressed(kb, s.GateUpKey.Value) ? 1 : -1;
            s.GateThresholdDb.Value = Math.Clamp(s.GateThresholdDb.Value + dir * GateStep, Settings.MinGateDb, Settings.MaxGateDb);
            float level = Plugin.LastMicLevelDb;
            Saved(config, $"Noise gate {s.GateThresholdDb.Value:0} dB (mic now {(float.IsNaN(level) ? "?" : level.ToString("0"))} dB)");
            return true;
        }
        if (Pressed(kb, s.PresetKey.Value))
        {
            var all = (Preset[])Enum.GetValues(typeof(Preset));
            s.Preset.Value = all[(Array.IndexOf(all, s.Preset.Value) + 1) % all.Length];
            Saved(config, $"Preset {s.Preset.Value}");
            return true;
        }
        return false;
    }

    /// <summary>F1-F12 by property (as before), any other Input System key by name ("Space", "Numpad1").</summary>
    private static bool Pressed(Keyboard kb, string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        if (Keys.TryGetValue(key, out var get)) return get(kb).wasPressedThisFrame;
        return Enum.TryParse(key, true, out Key k) && k != Key.None && kb[k].wasPressedThisFrame;
    }

    /// <summary>
    /// BepInEx saves the file on every change, before raising SettingChanged: remember the new stamp
    /// so our own saves (hotkeys, Mod Settings) aren't mistaken for an edit of the file.
    /// </summary>
    public static void MarkOwnSave(ConfigFile config) => _configStamp = Stamp(config);

    private static void Saved(ConfigFile config, string what)
    {
        Plugin.Logger.LogInfo(what);
        Toast.Show($"Mic passthrough: {what}", _now);
    }

    private static bool PollConfigFile(ConfigFile config, float now)
    {
        if (now < _nextConfigCheck) return false;
        _nextConfigCheck = now + 1f;

        DateTime stamp = Stamp(config);
        if (_configStamp == default) { _configStamp = stamp; return false; }
        if (stamp == _configStamp) return false;
        _configStamp = stamp;
        config.Reload();
        _configStamp = Stamp(config);
        Plugin.Logger.LogInfo("Config file edited, reloaded");
        Toast.Show("Mic passthrough: settings reloaded", now);
        return true;
    }

    private static DateTime Stamp(ConfigFile config)
    {
        try { return File.GetLastWriteTimeUtc(config.ConfigFilePath); }
        catch { return default; }
    }
}
