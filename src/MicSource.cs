using System;
using Voxler;
using static MicPassthrough.Fmod;

namespace MicPassthrough;

/// <summary>
/// Finds the live FMOD record buffer for a mic, safely.
///
/// FMOD channel handles are validated by FMOD (a stale one just returns an error), but Sound
/// handles are raw pointers: passing a released one crashes the game. MicrophoneFmod.Sound can
/// hold a released pointer (seen as "connected False"), so we never use it directly. Instead we
/// start from the game's own mic channel and take the Sound it is currently playing, which FMOD
/// guarantees is alive.
/// </summary>
internal static class MicSource
{
    /// <summary>
    /// The game's "Master Bus" channel group, found by walking up from its mic channel. Putting our
    /// group under it makes passthrough follow the game's master volume. Null if not found.
    /// </summary>
    public static IntPtr FindMasterBus(MicrophoneFmod mic)
    {
        IntPtr ch = mic.channel.handle;
        if (ch == IntPtr.Zero || FMOD_Channel_GetChannelGroup(ch, out IntPtr group) != OK) return IntPtr.Zero;
        for (int depth = 0; group != IntPtr.Zero && depth < 8; depth++)
        {
            if (GroupName(group) == "Master Bus") return group;
            if (FMOD_ChannelGroup_GetParentGroup(group, out group) != OK) break;
        }
        return IntPtr.Zero;
    }

    public static bool TryResolve(MicrophoneFmod mic, out IntPtr system, out IntPtr sound, out string why)
    {
        system = IntPtr.Zero;
        sound = IntPtr.Zero;

        IntPtr ch = mic.channel.handle;
        if (ch == IntPtr.Zero) { why = "game mic channel not created"; return false; }
        if (FMOD_Channel_GetSystemObject(ch, out system) != OK || system == IntPtr.Zero) { why = "game mic channel not valid"; return false; }
        if (FMOD_Channel_IsPlaying(ch, out int playing) != OK || playing == 0) { why = "game mic channel not playing"; return false; }
        if (FMOD_Channel_GetCurrentSound(ch, out sound) != OK || sound == IntPtr.Zero) { why = "game mic channel has no sound"; return false; }
        if (FMOD_System_IsRecording(system, mic.DriverId, out int recording) != OK || recording == 0) { why = $"mic driver {mic.DriverId} not recording"; return false; }

        why = sound == mic.Sound.handle ? null : "game mic channel plays a different sound than MicrophoneFmod.Sound (using the channel's)";
        return true;
    }
}
