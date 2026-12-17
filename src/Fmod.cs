using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace MicPassthrough;

/// <summary>
/// Direct calls into the game's own FMOD library (libfmodstudio.so, already loaded by the game).
/// We use the C API instead of the interop FMOD wrapper, because many interop methods could not be
/// restored by BepInEx, and the C API needs nothing but the raw handles.
/// </summary>
internal static class Fmod
{
    private const string Lib = "fmodstudio";

    public const int OK = 0;
    public const uint TIMEUNIT_PCM = 2;
    public const int SOUND_FORMAT_PCM16 = 2, SOUND_FORMAT_PCMFLOAT = 5;

    // FMOD_CHANNELCONTROL_DSP_INDEX
    public const int DSP_HEAD = -1;
    public const int DSP_FADER = -2;
    public const int DSP_TAIL = -3;

    // FMOD_DSP_TYPE, in the order of the game's FMOD wrapper (FMOD 2.03: no plugin types)
    public const int DSP_TYPE_ECHO = 6;
    public const int DSP_TYPE_COMPRESSOR = 16;
    public const int DSP_TYPE_SFXREVERB = 17;
    public const int DSP_TYPE_HIGHPASS_SIMPLE = 23;

    // Parameter indices
    public const int ECHO_DELAY = 0, ECHO_FEEDBACK = 1, ECHO_DRYLEVEL = 2, ECHO_WETLEVEL = 3;
    public const int COMP_THRESHOLD = 0, COMP_RATIO = 1, COMP_ATTACK = 2, COMP_RELEASE = 3, COMP_GAINMAKEUP = 4;
    public const int REVERB_DECAYTIME = 0, REVERB_EARLYDELAY = 1, REVERB_LATEDELAY = 2, REVERB_HFREFERENCE = 3,
        REVERB_HFDECAYRATIO = 4, REVERB_DIFFUSION = 5, REVERB_DENSITY = 6, REVERB_LOWSHELFFREQUENCY = 7,
        REVERB_LOWSHELFGAIN = 8, REVERB_HIGHCUT = 9, REVERB_EARLYLATEMIX = 10, REVERB_WETLEVEL = 11, REVERB_DRYLEVEL = 12;
    public const int HIGHPASS_CUTOFF = 0;

    /// <summary>
    /// Point "fmodstudio" at the game's copy of the library: libfmodstudio.so on the native Linux
    /// build, fmodstudio.dll on Windows/Proton (untested). The game has already loaded it, so this
    /// returns the same instance.
    /// </summary>
    public static void RegisterResolver(string gameRoot)
    {
        string file = OperatingSystem.IsWindows() ? "fmodstudio.dll" : "libfmodstudio.so";
        string path = Path.Combine(gameRoot, "StageTour_Data", "Plugins", "x86_64", file);
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, asm, search) =>
        {
            if (name != Lib) return IntPtr.Zero;
            if (File.Exists(path)) return NativeLibrary.Load(path);
            return NativeLibrary.TryLoad(file, out var h) ? h : IntPtr.Zero;
        });
    }

    // System
    [DllImport(Lib, EntryPoint = "FMOD5_System_GetVersion")] public static extern int FMOD_System_GetVersion(IntPtr system, out uint version, out uint buildnumber); // FMOD 2.03: buildnumber is required
    [DllImport(Lib, EntryPoint = "FMOD5_System_GetSoftwareFormat")] public static extern int FMOD_System_GetSoftwareFormat(IntPtr system, out int samplerate, out int speakermode, out int numrawspeakers);
    [DllImport(Lib, EntryPoint = "FMOD5_System_GetDSPBufferSize")] public static extern int FMOD_System_GetDSPBufferSize(IntPtr system, out uint bufferlength, out int numbuffers);
    [DllImport(Lib, EntryPoint = "FMOD5_System_GetRecordPosition")] public static extern int FMOD_System_GetRecordPosition(IntPtr system, int id, out uint position);
    [DllImport(Lib, EntryPoint = "FMOD5_System_IsRecording")] public static extern int FMOD_System_IsRecording(IntPtr system, int id, out int recording);
    [DllImport(Lib, EntryPoint = "FMOD5_System_PlaySound")] public static extern int FMOD_System_PlaySound(IntPtr system, IntPtr sound, IntPtr channelgroup, int paused, out IntPtr channel);
    [DllImport(Lib, EntryPoint = "FMOD5_System_CreateDSPByType")] public static extern int FMOD_System_CreateDSPByType(IntPtr system, int type, out IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD5_System_CreateChannelGroup")] public static extern int FMOD_System_CreateChannelGroup(IntPtr system, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, out IntPtr channelgroup);
    [DllImport(Lib, EntryPoint = "FMOD5_System_GetMasterChannelGroup")] public static extern int FMOD_System_GetMasterChannelGroup(IntPtr system, out IntPtr channelgroup);

    // Sound
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetFormat")] public static extern int FMOD_Sound_GetFormat(IntPtr sound, out int type, out int format, out int channels, out int bits);
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_Lock")] public static extern int FMOD_Sound_Lock(IntPtr sound, uint offset, uint length, out IntPtr ptr1, out IntPtr ptr2, out uint len1, out uint len2);
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_Unlock")] public static extern int FMOD_Sound_Unlock(IntPtr sound, IntPtr ptr1, IntPtr ptr2, uint len1, uint len2);
    // No FMOD_Sound_GetSystemObject on purpose: Sound handles are raw pointers, see MicSource.
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetLength")] public static extern int FMOD_Sound_GetLength(IntPtr sound, out uint length, uint lengthtype);
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetDefaults")] public static extern int FMOD_Sound_GetDefaults(IntPtr sound, out float frequency, out int priority);
    [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetMode")] public static extern int FMOD_Sound_GetMode(IntPtr sound, out uint mode);

    // Channel
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetSystemObject")] public static extern int FMOD_Channel_GetSystemObject(IntPtr channel, out IntPtr system);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetCurrentSound")] public static extern int FMOD_Channel_GetCurrentSound(IntPtr channel, out IntPtr sound);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_IsPlaying")] public static extern int FMOD_Channel_IsPlaying(IntPtr channel, out int isplaying);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_Stop")] public static extern int FMOD_Channel_Stop(IntPtr channel);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_SetPaused")] public static extern int FMOD_Channel_SetPaused(IntPtr channel, int paused);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetPaused")] public static extern int FMOD_Channel_GetPaused(IntPtr channel, out int paused);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_SetPosition")] public static extern int FMOD_Channel_SetPosition(IntPtr channel, uint position, uint postype);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetPosition")] public static extern int FMOD_Channel_GetPosition(IntPtr channel, out uint position, uint postype);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_SetFrequency")] public static extern int FMOD_Channel_SetFrequency(IntPtr channel, float frequency);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_SetVolume")] public static extern int FMOD_Channel_SetVolume(IntPtr channel, float volume);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetVolume")] public static extern int FMOD_Channel_GetVolume(IntPtr channel, out float volume);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetMute")] public static extern int FMOD_Channel_GetMute(IntPtr channel, out int mute);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetChannelGroup")] public static extern int FMOD_Channel_GetChannelGroup(IntPtr channel, out IntPtr channelgroup);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetNumDSPs")] public static extern int FMOD_Channel_GetNumDSPs(IntPtr channel, out int numdsps);
    [DllImport(Lib, EntryPoint = "FMOD5_Channel_GetDSP")] public static extern int FMOD_Channel_GetDSP(IntPtr channel, int index, out IntPtr dsp);

    // ChannelGroup
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_AddGroup")] public static extern int FMOD_ChannelGroup_AddGroup(IntPtr channelgroup, IntPtr group, int propagatedspclock, IntPtr connection);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_AddDSP")] public static extern int FMOD_ChannelGroup_AddDSP(IntPtr channelgroup, int index, IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_RemoveDSP")] public static extern int FMOD_ChannelGroup_RemoveDSP(IntPtr channelgroup, IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_SetVolume")] public static extern int FMOD_ChannelGroup_SetVolume(IntPtr channelgroup, float volume);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_GetVolume")] public static extern int FMOD_ChannelGroup_GetVolume(IntPtr channelgroup, out float volume);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_GetMute")] public static extern int FMOD_ChannelGroup_GetMute(IntPtr channelgroup, out int mute);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_GetParentGroup")] public static extern int FMOD_ChannelGroup_GetParentGroup(IntPtr channelgroup, out IntPtr group);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_GetName")] public static extern int FMOD_ChannelGroup_GetName(IntPtr channelgroup, byte[] name, int namelen);
    [DllImport(Lib, EntryPoint = "FMOD5_ChannelGroup_Release")] public static extern int FMOD_ChannelGroup_Release(IntPtr channelgroup);

    // DSP
    [DllImport(Lib, EntryPoint = "FMOD5_DSP_SetParameterFloat")] public static extern int FMOD_DSP_SetParameterFloat(IntPtr dsp, int index, float value);
    [DllImport(Lib, EntryPoint = "FMOD5_DSP_GetType")] public static extern int FMOD_DSP_GetType(IntPtr dsp, out int type);
    [DllImport(Lib, EntryPoint = "FMOD5_DSP_Release")] public static extern int FMOD_DSP_Release(IntPtr dsp);

    public static string GroupName(IntPtr group)
    {
        if (group == IntPtr.Zero) return "(none)";
        var buf = new byte[128];
        if (FMOD_ChannelGroup_GetName(group, buf, buf.Length) != OK) return "(?)";
        int len = Array.IndexOf(buf, (byte)0);
        return Encoding.UTF8.GetString(buf, 0, len < 0 ? buf.Length : len);
    }

    public static string Version(uint v) => $"{v >> 16:x}.{(v >> 8) & 0xff:x2}.{v & 0xff:x2}";
}
