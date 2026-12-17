using System;
using BepInEx.Logging;
using Voxler;
using static MicPassthrough.Fmod;

namespace MicPassthrough;

/// <summary>
/// Logs how the game itself sets up the mic in FMOD, once per song. Each line is logged as soon as
/// it's known, so a crash midway still shows how far it got. Only touches the record Sound after
/// MicSource has confirmed it is live (raw Sound pointers crash FMOD when stale).
/// </summary>
internal static class Diagnostics
{
    public static void Log(ManualLogSource log, MicrophoneFmod mic)
    {
        void L(string s) => log.LogInfo($"[diag] {s}");
        try
        {
            L($"driver {mic.DriverId}, started {mic.Started}, connected {mic.Connected}, energy {mic.Energy:0.000}, volume {mic.MicrophoneVolume}, frame rate {mic.MicrophoneFrameRate}");
            L($"game latency: desired {mic.desiredlatency}, actual {mic.actuallatency}, sound length {mic.soundlength}");
            L($"game static latency: LatencyMs {MicrophoneFmod.LatencyMs}, DriftMs {MicrophoneFmod.DriftMs}");
            L($"MicrophoneFmod.Sound 0x{mic.Sound.handle.ToInt64():x}, channel handle 0x{mic.channel.handle.ToInt64():x}");

            IntPtr ch = mic.channel.handle;
            if (ch == IntPtr.Zero) { L("no game mic channel"); return; }
            if (FMOD_Channel_GetSystemObject(ch, out IntPtr system) != OK) { L("game mic channel handle is stale"); return; }

            FMOD_System_GetVersion(system, out uint version, out _);
            FMOD_System_GetSoftwareFormat(system, out int rate, out int speakerMode, out _);
            FMOD_System_GetDSPBufferSize(system, out uint bufLen, out int numBufs);
            FMOD_System_IsRecording(system, mic.DriverId, out int recording);
            L($"FMOD {Fmod.Version(version)}, mixer {rate} Hz, speaker mode {speakerMode}, DSP buffer {bufLen} x {numBufs} (~{bufLen * numBufs * 1000f / Math.Max(rate, 1):0} ms), recording {recording != 0}");

            FMOD_Channel_IsPlaying(ch, out int playing);
            FMOD_Channel_GetPaused(ch, out int paused);
            FMOD_Channel_GetVolume(ch, out float vol);
            FMOD_Channel_GetMute(ch, out int mute);
            FMOD_Channel_GetCurrentSound(ch, out IntPtr current);
            L($"game mic channel: playing {playing != 0}, paused {paused != 0}, volume {vol}, muted {mute != 0}, current sound 0x{current.ToInt64():x}");

            if (FMOD_Channel_GetNumDSPs(ch, out int n) == OK)
            {
                var types = new System.Text.StringBuilder();
                for (int i = 0; i < n; i++)
                    if (FMOD_Channel_GetDSP(ch, i, out IntPtr dsp) == OK && FMOD_DSP_GetType(dsp, out int type) == OK)
                        types.Append($" {type}");
                L($"game mic channel DSPs (head to tail):{types}");
            }

            FMOD_Channel_GetChannelGroup(ch, out IntPtr group);
            for (int depth = 0; group != IntPtr.Zero && depth < 8; depth++)
            {
                FMOD_ChannelGroup_GetVolume(group, out float gv);
                FMOD_ChannelGroup_GetMute(group, out int gm);
                L($"{new string(' ', depth * 2)}-> group '{GroupName(group)}' volume {gv}, muted {gm != 0}");
                if (FMOD_ChannelGroup_GetParentGroup(group, out group) != OK) break;
            }

            if (MicSource.TryResolve(mic, out _, out IntPtr sound, out string why))
            {
                FMOD_Sound_GetLength(sound, out uint len, TIMEUNIT_PCM);
                FMOD_Sound_GetDefaults(sound, out float freq, out _);
                FMOD_Sound_GetMode(sound, out uint mode);
                L($"record sound (live): {len} samples @ {freq} Hz, mode 0x{mode:x}{(why != null ? $"; note: {why}" : "")}");
            }
            else L($"record sound not usable yet: {why}");
        }
        catch (Exception e)
        {
            log.LogWarning($"Diagnostics failed: {e}");
        }
    }
}
