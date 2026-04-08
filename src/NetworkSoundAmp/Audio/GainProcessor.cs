namespace NetworkSoundAmp.Audio;

/// <summary>
/// Applies gain with linear ramp interpolation to avoid click noise.
/// Each channel has its own GainProcessor instance.
/// </summary>
public class GainProcessor
{
    private float _currentGain;
    private float _targetGain;
    private float _masterGain = 1.0f;
    private float _currentMasterGain = 1.0f;
    private float _targetMasterGain = 1.0f;
    private bool _muted;

    private readonly int _sampleRate;
    private readonly float _rampTimeSeconds;
    private int _rampSamplesRemaining;
    private int _masterRampSamplesRemaining;
    private float _gainIncrement;
    private float _masterGainIncrement;
    private int _rampLengthSamples;

    public float ChannelGain
    {
        get => _targetGain;
        set => SetChannelGain(value);
    }

    public float MasterGain
    {
        get => _targetMasterGain;
        set => SetMasterGain(value);
    }

    public bool Muted
    {
        get => _muted;
        set => _muted = value;
    }

    public float EffectiveGain => _muted ? 0.0f : _currentGain * _currentMasterGain;

    public GainProcessor(int sampleRate, float rampTimeMs = 10.0f)
    {
        _sampleRate = sampleRate;
        _rampTimeSeconds = rampTimeMs / 1000.0f;
        _rampLengthSamples = (int)(_sampleRate * _rampTimeSeconds);
        if (_rampLengthSamples < 1) _rampLengthSamples = 1;

        _currentGain = 1.0f;
        _targetGain = 1.0f;
        _currentMasterGain = 1.0f;
        _targetMasterGain = 1.0f;
    }

    private void SetChannelGain(float value)
    {
        value = Math.Clamp(value, 0.0f, 1.0f);
        if (Math.Abs(value - _targetGain) < float.Epsilon) return;

        _targetGain = value;
        _rampSamplesRemaining = _rampLengthSamples;
        _gainIncrement = (_targetGain - _currentGain) / _rampSamplesRemaining;
    }

    private void SetMasterGain(float value)
    {
        value = Math.Clamp(value, 0.0f, 1.0f);
        if (Math.Abs(value - _targetMasterGain) < float.Epsilon) return;

        _targetMasterGain = value;
        _masterRampSamplesRemaining = _rampLengthSamples;
        _masterGainIncrement = (_targetMasterGain - _currentMasterGain) / _masterRampSamplesRemaining;
    }

    /// <summary>
    /// Process samples in-place, applying gain with ramp interpolation and output clamping.
    /// </summary>
    public void Process(float[] samples, int offset, int count)
    {
        for (int i = 0; i < count; i++)
        {
            // Advance channel gain ramp
            if (_rampSamplesRemaining > 0)
            {
                _currentGain += _gainIncrement;
                _rampSamplesRemaining--;
                if (_rampSamplesRemaining == 0)
                    _currentGain = _targetGain;
            }

            // Advance master gain ramp
            if (_masterRampSamplesRemaining > 0)
            {
                _currentMasterGain += _masterGainIncrement;
                _masterRampSamplesRemaining--;
                if (_masterRampSamplesRemaining == 0)
                    _currentMasterGain = _targetMasterGain;
            }

            float effectiveGain = _muted ? 0.0f : _currentGain * _currentMasterGain;
            float sample = samples[offset + i] * effectiveGain;

            // Clamp output to -1.0..1.0
            samples[offset + i] = Math.Clamp(sample, -1.0f, 1.0f);
        }
    }

    /// <summary>
    /// Process samples in-place (convenience overload for entire array).
    /// </summary>
    public void Process(float[] samples)
    {
        Process(samples, 0, samples.Length);
    }
}
