using System;
using HarmonyLib;
using RebirthClient.Gameplay.Controllers;
using UnityEngine;
using Voxler;

namespace MicPassthrough;

/// <summary>
/// Hooks only parameterless VocalsController methods: other Stage Tour mods found that Harmony
/// patches on methods with struct parameters crash the game.
/// Every patch catches its own exceptions, since one escaping into native code would crash it.
/// </summary>
internal static class Patches
{
    private static string _lastWhy;

    [HarmonyPatch(typeof(VocalsController), nameof(VocalsController.GameplayUpdate))]
    [HarmonyPostfix]
    private static void GameplayUpdate_Postfix(VocalsController __instance)
    {
        try
        {
            Settings s = Plugin.Settings;
            RunMode mode = s.Mode.Value;
            if (mode == RunMode.HookOnly) { Plugin.Trace("GameplayUpdate hook reached"); return; }

            // Hotkeys and config edits, also while paused.
            float now = Time.unscaledTime;
            Toast.Update(now);
            // Hotkeys and file edits change settings; so can other mods' settings screens.
            // All of them raise SettingChanged, picked up here.
            Hotkeys.Poll(Plugin.Instance.Config, s, now);
            if (Plugin.TakeSettingsChanged())
            {
                if (!s.Enabled.Value) Plugin.RemoveAll();
                else Plugin.ApplySettingsToAll();
            }
            if (!s.Enabled.Value) return;

            // GameplayUpdate keeps running in the pause menu, so check the pause flag ourselves.
            // Read the backing field directly rather than calling the getter.
            var manager = __instance._GameplayManager_k__BackingField;
            if (manager != null && manager._Paused_k__BackingField)
            {
                Plugin.PauseSinger(__instance.Pointer);
                return;
            }

            MicrophoneFmod mic = __instance._microphone?._microphone;
            if (mic == null) return;

            // Re-checked every frame: if the game drops or swaps its record buffer, stop using it.
            if (!MicSource.TryResolve(mic, out IntPtr system, out IntPtr sound, out string why))
            {
                if (why != _lastWhy) { Plugin.Logger.LogInfo($"Waiting for mic: {why}"); _lastWhy = why; }
                Plugin.Remove(__instance.Pointer);
                return;
            }
            if (why != null && why != _lastWhy) Plugin.Logger.LogInfo(why);
            _lastWhy = why;
            if (mode == RunMode.DiagnosticsOnly)
            {
                if (s.Diagnostics.Value && Plugin.Once(__instance.Pointer)) Diagnostics.Log(Plugin.Logger, mic);
                return;
            }

            int driver = mic.DriverId;
            var p = Plugin.GetOrCreate(__instance.Pointer, sound, driver, () =>
            {
                if (s.Diagnostics.Value) Diagnostics.Log(Plugin.Logger, mic);
                IntPtr master = MicSource.FindMasterBus(mic);
                LogGameLevels(__instance, master);
                IntPtr parent = s.FollowGameVolume.Value ? master : IntPtr.Zero;
                return Passthrough.Create(Plugin.Logger, system, sound, driver, parent, s);
            });
            if (p == null) return;
            p.SetStarPower(__instance._isStarPowerActive);
            p.Tick();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogError($"GameplayUpdate: {e}");
        }
    }

    /// <summary>The game's own volume levels at song start: its master bus and the player's mic volume slider.</summary>
    private static void LogGameLevels(VocalsController controller, IntPtr masterBus)
    {
        try
        {
            string bus = masterBus == IntPtr.Zero ? "not found"
                : Fmod.FMOD_ChannelGroup_GetVolume(masterBus, out float v) == Fmod.OK ? $"{v:0.00}" : "?";
            var micSettings = controller._microphone?._microphoneSettings;
            string slider = micSettings == null ? "?" : $"{micSettings._MicrophoneVolume_k__BackingField:0.00}";
            Plugin.Logger.LogInfo($"Game levels: Master Bus volume {bus}, player mic volume slider {slider}");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Game levels: {e.Message}"); }
    }

    [HarmonyPatch(typeof(VocalsController), nameof(VocalsController.OnDestroy))]
    [HarmonyPrefix]
    private static void OnDestroy_Prefix(VocalsController __instance)
    {
        try { Toast.Hide(); Plugin.Remove(__instance.Pointer); }
        catch (Exception e) { Plugin.Logger.LogError($"OnDestroy: {e}"); }
    }
}
