using System.Collections.Concurrent;

namespace NetworkSoundAmp.Audio;

/// <summary>
/// Simple jitter buffer to absorb timing variations in incoming RTP packets.
/// Buffers a configurable number of packets before releasing samples.
/// </summary>
public class JitterBuffer
{
    private readonly ConcurrentQueue<float[]> _queue = new();
    private readonly int _targetDepth;
    private readonly int _maxDepth;
    private volatile bool _primed;
    private volatile int _underrunCount;

    public int Depth => _queue.Count;
    public bool IsPrimed => _primed;
    public int UnderrunCount => _underrunCount;

    /// <param name="targetDepthPackets">Number of packets to buffer before playback starts</param>
    /// <param name="maxDepthPackets">Maximum buffer depth (excess packets are discarded)</param>
    public JitterBuffer(int targetDepthPackets = 5, int maxDepthPackets = 50)
    {
        _targetDepth = targetDepthPackets;
        _maxDepth = maxDepthPackets;
    }

    /// <summary>
    /// Add received samples (one packet worth) to the buffer.
    /// </summary>
    public void Write(float[] samples)
    {
        // Limit queue size to prevent memory growth
        if (_queue.Count >= _maxDepth)
        {
            _queue.TryDequeue(out _);
        }

        _queue.Enqueue(samples);

        if (!_primed && _queue.Count >= _targetDepth)
        {
            _primed = true;
        }
    }

    /// <summary>
    /// Read samples from the buffer. Returns null if buffer is empty (underrun).
    /// </summary>
    public float[]? Read()
    {
        if (!_primed)
            return null;

        if (_queue.TryDequeue(out var samples))
            return samples;

        Interlocked.Increment(ref _underrunCount);
        _primed = false;
        return null;
    }

    public void Reset()
    {
        while (_queue.TryDequeue(out _)) { }
        _primed = false;
    }
}
