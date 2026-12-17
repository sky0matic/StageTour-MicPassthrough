using System;
using System.Collections.Generic;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace MicPassthrough;

[BepInPlugin(Guid, Name, Version)]
public sealed class Plugin : BasePlugin
{
    public const string Guid = "community.stagetour.micpassthrough";
    public const string Name = "Mic Passthrough";
    public const string Version = "0.1.0";

    private const long StaleAfterMs = 250;

    internal static ManualLogSource Logger;
    internal static Plugin Instance;
    /// <summary>Latest mic level (dBFS) of the most recent singer, for the gate hotkey message.</summary>
    internal static float LastMicLevelDb = float.NaN;
    internal static Settings Settings;
    private static volatile bool _settingsChanged;

    /// <summary>True once after any setting changed (then apply it to running passthroughs).</summary>
    internal static bool TakeSettingsChanged()
    {
        if (!_settingsChanged) return false;
        _settingsChanged = false;
        return true;
    }

    // One passthrough per singing player, keyed by the VocalsController's native pointer.
    private static readonly Dictionary<IntPtr, Passthrough> Singers = new();
    private static readonly object SingersLock = new();
    private static Timer _watchdog;

    public override void Load()
    {
        Logger = Log;
        Instance = this;
        Settings = new Settings(Config);
        Fmod.RegisterResolver(Paths.GameRootPath);

        // Any change to a setting (a hotkey, an in-game settings screen, a reloaded file) is applied on
        // the next gameplay frame. BepInEx has already saved the file when this runs.
        Config.SettingChanged += (_, _) =>
        {
            Hotkeys.MarkOwnSave(Config);
            _settingsChanged = true;
        };

        new Harmony(Guid).PatchAll(typeof(Patches));
        _watchdog = new Timer(_ => Watchdog(), null, 100, 100);

        Log.LogInfo($"{Name} {Version} loaded (enabled: {Settings.Enabled.Value}, preset: {Settings.Preset.Value})");
    }

    // Step-by-step logging for the first song, so a crash shows exactly where it happened.
    private static int _traceLeft = 60;
    internal static void Trace(string step)
    {
        if (_traceLeft <= 0) return;
        _traceLeft--;
        Logger.LogInfo($"[trace] {step}");
    }

    internal static Passthrough GetOrCreate(IntPtr controller, IntPtr sound, int driver, Func<Passthrough> create)
    {
        lock (SingersLock)
        {
            if (Singers.TryGetValue(controller, out var p))
            {
                if (p.Sound == sound) return p;
                // The mic was swapped or reconnected: start over on the new buffer.
                p.Dispose();
                Singers.Remove(controller);
            }
            p = create();
            if (p != null) Singers[controller] = p;
            return p;
        }
    }

    internal static void Remove(IntPtr controller)
    {
        lock (SingersLock)
        {
            if (!Singers.TryGetValue(controller, out var p)) return;
            p.Dispose();
            Singers.Remove(controller);
            Logger.LogInfo("Passthrough off");
        }
    }

    private static readonly HashSet<IntPtr> Seen = new();
    /// <summary>True the first time it's asked about this controller.</summary>
    internal static bool Once(IntPtr controller)
    {
        lock (SingersLock) return Seen.Add(controller);
    }

    internal static void PauseSinger(IntPtr controller)
    {
        lock (SingersLock)
            if (Singers.TryGetValue(controller, out var p)) p.Pause();
    }

    internal static void ApplySettingsToAll()
    {
        lock (SingersLock)
            foreach (var p in Singers.Values) p.Apply(Settings);
    }

    internal static void RemoveAll()
    {
        lock (SingersLock)
        {
            foreach (var p in Singers.Values) p.Dispose();
            if (Singers.Count > 0) Logger.LogInfo("Passthrough off");
            Singers.Clear();
        }
    }

    private static void Watchdog()
    {
        try
        {
            lock (SingersLock)
                foreach (var p in Singers.Values) p.PauseIfStale(StaleAfterMs);
        }
        catch (Exception e) { Logger.LogError($"Watchdog: {e}"); }
    }
}
