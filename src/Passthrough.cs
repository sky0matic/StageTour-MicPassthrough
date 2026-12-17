using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using static MicPassthrough.Fmod;

namespace MicPassthrough;

/// <summary>
/// Plays one singer's FMOD recording buffer back on our own channel, a fixed distance behind the
/// record cursor, through our own effect chain. Follows FMOD's "record" example: it nudges the
/// playback frequency to stop the record and output clocks from drifting apart.
///
/// Thread safety: Tick runs on the game's main thread; PauseIfStale runs on a watchdog thread.
/// Both take the lock. The FMOD core API is thread-safe by default.
/// </summary>
internal sealed class Passthrough : IDisposable
{
    private readonly object _lock = new();
    private readonly ManualLogSource _log;
    private readonly IntPtr _system, _sound, _group;
    private readonly int _driver;
    private readonly uint _soundLength;
    private readonly float _rate;
    private readonly uint _driftThreshold;
    private uint _desiredLatency;
    private readonly List<IntPtr> _dsps = new();
    private IntPtr _reverb, _echo, _comp, _highpass;
    private Settings _settings;
    private EffectParams _base;
    private bool _starPower;
    private float _starMix;
    private long _lastRampMs;
    private readonly NoiseGate _gate = new();
    private int _format, _frameBytes;
    private float _appliedGain = -1f, _gateGain = 1f;
    private long _lastGateMs;

    private IntPtr _channel;
    private uint _lastRecordPos, _lastPlayPos;
    private long _recorded, _played;
    private float _smoothedLatency;
    private int _freqState; // -1 slow, 0 normal, 1 fast
    private bool _paused, _needsResync = true, _disposed;
    private long _lastTickMs;
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    public IntPtr Sound => _sound;

    private Passthrough(ManualLogSource log, IntPtr system, IntPtr sound, int driver, uint soundLength, float rate, IntPtr group, Settings s)
    {
        _log = log; _system = system; _sound = sound; _driver = driver; _soundLength = soundLength; _rate = rate; _group = group;
        _desiredLatency = (uint)(rate * s.LatencyMs.Value / 1000f);
        _driftThreshold = Math.Max(1u, (uint)(rate * 2 / 1000f)); // ±2 ms
        _smoothedLatency = _desiredLatency;
        _lastRecordPos = uint.MaxValue;
    }

    /// <summary>
    /// Set up passthrough for a mic's record Sound. The system and sound must come from
    /// MicSource.TryResolve, which checks they are live. Returns null (and logs why) on failure.
    /// </summary>
    public static Passthrough Create(ManualLogSource log, IntPtr system, IntPtr sound, int driver, IntPtr parent, Settings s)
    {
        if (FMOD_Sound_GetLength(sound, out uint length, TIMEUNIT_PCM) != OK || length == 0) { log.LogWarning("Mic sound has no length"); return null; }
        if (FMOD_Sound_GetDefaults(sound, out float rate, out _) != OK || rate <= 0) { log.LogWarning("Mic sound has no sample rate"); return null; }

        Plugin.Trace($"Create: system 0x{system.ToInt64():x}, {length} samples @ {rate} Hz; creating channel group");
        if (FMOD_System_CreateChannelGroup(system, "MicPassthrough", out IntPtr group) != OK) { log.LogWarning("Could not create channel group"); return null; }
        // Under the game's Master Bus if given (follows its master volume), else FMOD's own master.
        string parentName = "FMOD master (ignores game volume)";
        if (parent == IntPtr.Zero || FMOD_ChannelGroup_AddGroup(parent, group, 1, IntPtr.Zero) != OK)
        {
            if (FMOD_System_GetMasterChannelGroup(system, out IntPtr master) == OK)
                FMOD_ChannelGroup_AddGroup(master, group, 1, IntPtr.Zero);
        }
        else parentName = "game Master Bus";
        FMOD_ChannelGroup_SetVolume(group, s.Volume.Value);
        Plugin.Trace("Create: channel group ready; adding effects");

        var p = new Passthrough(log, system, sound, driver, length, rate, group, s);
        if (FMOD_Sound_GetFormat(sound, out _, out int format, out int channels, out int bits) == OK
            && (format == SOUND_FORMAT_PCM16 || format == SOUND_FORMAT_PCMFLOAT) && channels > 0)
        {
            p._format = format;
            p._frameBytes = channels * bits / 8;
        }
        else log.LogWarning($"Noise gate off: unsupported mic format {format}, {channels} ch, {bits} bit");
        p.ConfigureGate(s);
        p.BuildEffects();
        p._settings = s;
        p._base = EffectParams.For(s.Preset.Value, s);
        p.ApplyEffects(p._base);
        log.LogInfo($"Passthrough on for mic driver {driver}: {rate} Hz, buffer {length} samples, latency {s.LatencyMs.Value} ms, preset {s.Preset.Value}, volume {s.Volume.Value}, routed to {parentName}");
        return p;
    }

    /// <summary>
    /// Builds high-pass -> compressor -> echo -> reverb on our group. Each DSP added at the tail
    /// goes before the previous one in the signal path, so add them output-side first.
    /// </summary>
    private void BuildEffects()
    {
        _reverb = AddDsp(DSP_TYPE_SFXREVERB, "reverb");
        _echo = AddDsp(DSP_TYPE_ECHO, "echo");
        _comp = AddDsp(DSP_TYPE_COMPRESSOR, "compressor");
        _highpass = AddDsp(DSP_TYPE_HIGHPASS_SIMPLE, "high-pass");
    }

    /// <summary>Sets every effect parameter. Safe to call while playing.</summary>
    private void ApplyEffects(EffectParams e)
    {
        if (_reverb != IntPtr.Zero)
        {
            Set(_reverb, REVERB_DECAYTIME, e.ReverbDecayMs);
            Set(_reverb, REVERB_EARLYDELAY, 10);
            Set(_reverb, REVERB_LATEDELAY, e.ReverbPreDelayMs);
            Set(_reverb, REVERB_HFREFERENCE, 5000);
            Set(_reverb, REVERB_HFDECAYRATIO, 60);
            Set(_reverb, REVERB_DIFFUSION, 90);
            Set(_reverb, REVERB_DENSITY, 100);
            Set(_reverb, REVERB_LOWSHELFFREQUENCY, 250);
            Set(_reverb, REVERB_LOWSHELFGAIN, -6);
            Set(_reverb, REVERB_HIGHCUT, e.ReverbHighCutHz);
            Set(_reverb, REVERB_EARLYLATEMIX, 60);
            Set(_reverb, REVERB_WETLEVEL, e.ReverbWetDb);
            Set(_reverb, REVERB_DRYLEVEL, 0);
        }
        if (_echo != IntPtr.Zero)
        {
            Set(_echo, ECHO_DELAY, e.EchoDelayMs);
            Set(_echo, ECHO_FEEDBACK, e.EchoFeedbackPct);
            Set(_echo, ECHO_DRYLEVEL, 0);
            Set(_echo, ECHO_WETLEVEL, e.EchoWetDb);
        }
        if (_comp != IntPtr.Zero)
        {
            Set(_comp, COMP_THRESHOLD, e.CompThresholdDb);
            Set(_comp, COMP_RATIO, e.CompRatio);
            Set(_comp, COMP_ATTACK, e.CompAttackMs);
            Set(_comp, COMP_RELEASE, e.CompReleaseMs);
            Set(_comp, COMP_GAINMAKEUP, e.CompMakeupDb);
        }
        if (_highpass != IntPtr.Zero) Set(_highpass, HIGHPASS_CUTOFF, e.HighpassHz);
    }

    /// <summary>Live update of volume and effects, e.g. after a hotkey or config file edit.</summary>
    public void Apply(Settings s)
    {
        lock (_lock)
        {
            if (_disposed) return;
            FMOD_ChannelGroup_SetVolume(_group, s.Volume.Value);
            _settings = s;
            ConfigureGate(s);
            _base = EffectParams.For(s.Preset.Value, s);
            ApplyEffects(_starMix > 0f ? _base.WithStarPower(s, _starMix) : _base);
            uint latency = (uint)(_rate * s.LatencyMs.Value / 1000f);
            if (latency != _desiredLatency)
            {
                _desiredLatency = latency;
                _needsResync = true; // jump straight to the new distance behind the mic
            }
        }
    }

    private IntPtr AddDsp(int type, string name)
    {
        if (FMOD_System_CreateDSPByType(_system, type, out IntPtr dsp) != OK) { _log.LogWarning($"Could not create {name} effect"); return IntPtr.Zero; }
        Plugin.Trace($"Create: {name} effect created");
        int r = FMOD_ChannelGroup_AddDSP(_group, DSP_TAIL, dsp);
        if (r != OK) { _log.LogWarning($"Could not add {name} effect (FMOD error {r})"); FMOD_DSP_Release(dsp); return IntPtr.Zero; }
        _dsps.Add(dsp);
        return dsp;
    }

    private void Set(IntPtr dsp, int param, float value)
    {
        int r = FMOD_DSP_SetParameterFloat(dsp, param, value);
        if (r != OK) _log.LogWarning($"Effect parameter {param} = {value} rejected (FMOD error {r})");
    }

    /// <summary>Star Power on or off; the effects swell over StarPowerRampMs.</summary>
    public void SetStarPower(bool active) => _starPower = active && _settings.StarPowerEnabled.Value;

    private void RampStarPower(long nowMs)
    {
        long dt = _lastRampMs == 0 ? 0 : nowMs - _lastRampMs;
        _lastRampMs = nowMs;
        float target = _starPower ? 1f : 0f;
        if (_starMix == target) return;
        float step = dt / Math.Max(1f, _settings.StarPowerRampMs.Value);
        _starMix = target > _starMix ? Math.Min(target, _starMix + step) : Math.Max(target, _starMix - step);
        ApplyEffects(_base.WithStarPower(_settings, _starMix));
    }

    /// <summary>Called every gameplay frame for this singer.</summary>
    public void Tick()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _lastTickMs = Clock.ElapsedMilliseconds;
            RampStarPower(_lastTickMs);

            if (FMOD_System_GetRecordPosition(_system, _driver, out uint recordPos) != OK) { Plugin.Trace("Tick: no record position"); return; }
            Plugin.Trace($"Tick: record position {recordPos}, recorded {_recorded}, channel 0x{_channel.ToInt64():x}");
            if (_lastRecordPos == uint.MaxValue) _lastRecordPos = recordPos;
            uint fresh = Wrap(recordPos, _lastRecordPos);
            uint freshStart = _lastRecordPos;
            _recorded += fresh;
            _lastRecordPos = recordPos;
            UpdateGate(freshStart, fresh);

            bool playing = _channel != IntPtr.Zero && FMOD_Channel_IsPlaying(_channel, out int isPlaying) == OK && isPlaying != 0;
            if (!playing)
            {
                // Wait until there is enough recorded audio to sit behind.
                if (_recorded < _desiredLatency) return;
                Plugin.Trace("Tick: starting playback channel");
                int r = FMOD_System_PlaySound(_system, _sound, _group, 1, out _channel);
                Plugin.Trace($"Tick: PlaySound result {r}, channel 0x{_channel.ToInt64():x}");
                if (r != OK) { _channel = IntPtr.Zero; return; }
                FMOD_Channel_SetVolume(_channel, _gateGain);
                _appliedGain = _gateGain;
                _needsResync = true;
                _paused = true;
            }

            if (_needsResync)
            {
                uint start = (uint)((recordPos + _soundLength - _desiredLatency % _soundLength) % _soundLength);
                FMOD_Channel_SetPosition(_channel, start, TIMEUNIT_PCM);
                FMOD_Channel_SetFrequency(_channel, _rate);
                _lastPlayPos = start;
                _played = _recorded - _desiredLatency;
                _smoothedLatency = _desiredLatency;
                _freqState = 0;
                _needsResync = false;
            }

            if (_paused)
            {
                FMOD_Channel_SetPaused(_channel, 0);
                _paused = false;
                return;
            }

            if (FMOD_Channel_GetPosition(_channel, out uint playPos, TIMEUNIT_PCM) != OK) return;
            _played += Wrap(playPos, _lastPlayPos);
            _lastPlayPos = playPos;

            long latency = _recorded - _played;
            // Way off (stall, device hiccup): jump back into place instead of drifting there.
            if (latency < 0 || latency > _soundLength / 2) { _needsResync = true; return; }

            _smoothedLatency = 0.97f * _smoothedLatency + 0.03f * latency;
            int state =
                _smoothedLatency < _desiredLatency - _driftThreshold ? -1 :
                _smoothedLatency > _desiredLatency + _driftThreshold ? 1 :
                (_freqState != 0 && Math.Abs(_smoothedLatency - _desiredLatency) < _driftThreshold / 2f) ? 0 : _freqState;
            if (state != _freqState)
            {
                _freqState = state;
                FMOD_Channel_SetFrequency(_channel, _rate + state * _rate / 50f);
            }
        }
    }

    /// <summary>Watchdog: pause once gameplay stops ticking (loading, scene changes).</summary>
    public void PauseIfStale(long staleAfterMs)
    {
        lock (_lock)
        {
            if (Clock.ElapsedMilliseconds - _lastTickMs < staleAfterMs) return;
            PauseLocked();
        }
    }

    /// <summary>Silence now (game paused); the next Tick resumes in sync.</summary>
    public void Pause()
    {
        lock (_lock) PauseLocked();
    }

    private void PauseLocked()
    {
        if (_disposed || _paused || _channel == IntPtr.Zero) return;
        FMOD_Channel_SetPaused(_channel, 1);
        _paused = true;
        _needsResync = true;
    }

    private void ConfigureGate(Settings s)
    {
        _gate.Enabled = s.GateEnabled.Value && _frameBytes > 0;
        _gate.ThresholdDb = s.GateThresholdDb.Value;
        _gate.FloorGain = NoiseGate.GainFromRangeDb(s.GateRangeDb.Value);
        _gate.HoldMs = s.GateHoldMs.Value;
        _gate.ReleaseMs = s.GateReleaseMs.Value;
    }

    /// <summary>
    /// Measures the audio recorded since last frame. It is LatencyMs ahead of what's playing, so the
    /// gate opens just before your first word reaches the speakers. The gain goes on our playback
    /// channel, before the effects. Only called on the main thread right after MicSource confirmed
    /// the sound is live, as Sound handles are raw pointers.
    /// </summary>
    private void UpdateGate(uint start, uint count)
    {
        long now = _lastTickMs;
        float dt = _lastGateMs == 0 ? 0f : now - _lastGateMs;
        _lastGateMs = now;
        if (_frameBytes == 0 || count == 0) return;

        count = Math.Min(count, _soundLength / 4);
        float level = MeasureDb(start, count);
        Plugin.LastMicLevelDb = level;
        float gain = _gateGain = _gate.Process(level, dt);
        if (_channel != IntPtr.Zero && Math.Abs(gain - _appliedGain) > 0.001f)
        {
            FMOD_Channel_SetVolume(_channel, gain);
            _appliedGain = gain;
        }
    }

    private unsafe float MeasureDb(uint startSample, uint samples)
    {
        if (FMOD_Sound_Lock(_sound, startSample * (uint)_frameBytes, samples * (uint)_frameBytes,
                out IntPtr p1, out IntPtr p2, out uint l1, out uint l2) != OK) return -100f;
        double sum = 0; long n = 0;
        try
        {
            Accumulate(p1, l1, ref sum, ref n);
            Accumulate(p2, l2, ref sum, ref n);
        }
        finally { FMOD_Sound_Unlock(_sound, p1, p2, l1, l2); }
        if (n == 0) return -100f;
        double rms = Math.Sqrt(sum / n);
        return rms <= 1e-5 ? -100f : (float)(20 * Math.Log10(rms));
    }

    private unsafe void Accumulate(IntPtr ptr, uint bytes, ref double sum, ref long n)
    {
        if (ptr == IntPtr.Zero || bytes == 0) return;
        if (_format == SOUND_FORMAT_PCM16)
        {
            short* s = (short*)ptr;
            for (uint i = 0, c = bytes / 2; i < c; i++) { double v = s[i] / 32768.0; sum += v * v; }
            n += bytes / 2;
        }
        else
        {
            float* f = (float*)ptr;
            for (uint i = 0, c = bytes / 4; i < c; i++) { double v = f[i]; sum += v * v; }
            n += bytes / 4;
        }
    }

    private uint Wrap(uint now, uint before) => now >= before ? now - before : now + _soundLength - before;

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            if (_gate.Measurements > 100)
                _log.LogInfo($"Mic levels this song: quiet ~{_gate.Percentile(0.10f):0} dB, typical {_gate.Percentile(0.50f):0} dB, loud ~{_gate.Percentile(0.90f):0} dB (gate threshold {_gate.ThresholdDb:0} dB)");
            if (_channel != IntPtr.Zero) FMOD_Channel_Stop(_channel);
            foreach (IntPtr dsp in _dsps)
            {
                FMOD_ChannelGroup_RemoveDSP(_group, dsp);
                FMOD_DSP_Release(dsp);
            }
            _dsps.Clear();
            FMOD_ChannelGroup_Release(_group);
        }
    }
}
