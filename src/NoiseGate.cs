using System;

namespace MicPassthrough;

/// <summary>
/// Gate with hysteresis and hold: opens when the mic goes above the threshold, closes after it has
/// stayed below (threshold - hysteresis) for HoldMs, then fades down over ReleaseMs. It returns a
/// gain to put on the passthrough channel, before the effects, so reverb and echo tails ring out
/// naturally. It also keeps a level histogram for the song, to report the mic's noise floor.
/// </summary>
internal sealed class NoiseGate
{
    public bool Enabled = true;
    public float ThresholdDb = -45f;
    public float HysteresisDb = 6f;
    public float HoldMs = 200f;
    public float AttackMs = 5f;
    public float ReleaseMs = 150f;
    public float FloorGain;            // gain when closed (0 = silent)

    private bool _open;
    private float _holdLeft;
    private float _gain;

    private const int MinDb = -100;
    private readonly int[] _histogram = new int[-MinDb + 1]; // 1 dB bins, -100..0 dBFS
    private int _samples;

    public float Process(float levelDb, float dtMs)
    {
        Record(levelDb);
        if (!Enabled) return _gain = 1f;

        if (levelDb >= ThresholdDb) { _open = true; _holdLeft = HoldMs; }
        else if (levelDb >= ThresholdDb - HysteresisDb) { if (_open) _holdLeft = HoldMs; }
        else if (_open && (_holdLeft -= dtMs) <= 0f) _open = false;

        float target = _open ? 1f : FloorGain;
        float span = Math.Max(1e-3f, 1f - FloorGain);
        float step = span * dtMs / Math.Max(1f, target > _gain ? AttackMs : ReleaseMs);
        _gain = target > _gain ? Math.Min(target, _gain + step) : Math.Max(target, _gain - step);
        return _gain;
    }

    private void Record(float levelDb)
    {
        int bin = (int)Math.Round(Math.Clamp(levelDb, MinDb, 0f)) - MinDb;
        _histogram[bin]++;
        _samples++;
    }

    /// <summary>Level below which the given fraction of this song's measurements fall (dBFS).</summary>
    public float Percentile(float fraction)
    {
        if (_samples == 0) return float.NaN;
        int target = (int)(fraction * _samples), seen = 0;
        for (int i = 0; i < _histogram.Length; i++)
            if ((seen += _histogram[i]) > target) return i + MinDb;
        return 0f;
    }

    public int Measurements => _samples;

    public static float GainFromRangeDb(float rangeDb) => rangeDb >= 80f ? 0f : (float)Math.Pow(10, -rangeDb / 20f);
}
