namespace NetworkSoundAmp.Audio;

/// <summary>
/// Calculates peak level for audio samples.
/// Thread-safe for reading the current level from the UI thread.
/// </summary>
public class LevelMeter
{
    private volatile float _peakLevel;
    private readonly float _decayRate;
    private readonly int _sampleRate;

    /// <summary>Current peak level (0.0 to 1.0)</summary>
    public float PeakLevel => _peakLevel;

    /// <param name="sampleRate">Sample rate for decay calculation</param>
    /// <param name="decayTimeMs">Time in ms for peak to decay from 1.0 to 0.0</param>
    public LevelMeter(int sampleRate, float decayTimeMs = 300.0f)
    {
        _sampleRate = sampleRate;
        // Decay per sample
        _decayRate = 1.0f / (_sampleRate * decayTimeMs / 1000.0f);
    }

    /// <summary>
    /// Feed samples and update peak level.
    /// </summary>
    public void Process(float[] samples, int offset, int count)
    {
        float peak = _peakLevel;

        for (int i = 0; i < count; i++)
        {
            float abs = Math.Abs(samples[offset + i]);
            if (abs > peak)
                peak = abs;
            else
                peak -= _decayRate;
        }

        if (peak < 0) peak = 0;
        _peakLevel = peak;
    }

    public void Process(float[] samples)
    {
        Process(samples, 0, samples.Length);
    }

    public void Reset()
    {
        _peakLevel = 0;
    }
}
