using System.Net;
using NetworkSoundAmp.Models;
using NetworkSoundAmp.Network;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.Audio;

/// <summary>
/// Manages the complete audio processing pipeline for a single channel:
/// RTP Receive -> JitterBuffer -> Gain -> Level Metering -> RTP Send.
/// Each channel is independent with no cross-channel interaction.
/// </summary>
public class ChannelPipeline : IDisposable
{
    private readonly int _channelIndex;
    private readonly Logger _logger;
    private readonly string _source;

    private readonly GainProcessor _gainProcessor;
    private readonly LevelMeter _inputMeter;
    private readonly LevelMeter _outputMeter;
    private readonly JitterBuffer _jitterBuffer;

    private Aes67Receiver? _receiver;
    private Aes67Sender? _sender;

    private AudioStreamConfig? _inputConfig;
    private AudioStreamConfig _outputConfig;

    private CancellationTokenSource? _processingCts;
    private Task? _processingTask;
    private bool _disposed;

    public int ChannelIndex => _channelIndex;
    public ChannelState State { get; private set; } = ChannelState.Disconnected;
    public float InputLevel => _inputMeter.PeakLevel;
    public float OutputLevel => _outputMeter.PeakLevel;
    public bool HasInputConfig => _inputConfig != null;
    public bool IsSending => _sender?.IsRunning ?? false;
    public bool IsReceiving => _receiver?.IsRunning ?? false;
    public int JitterBufferDepth => _jitterBuffer.Depth;
    public int UnderrunCount => _jitterBuffer.UnderrunCount;

    public GainProcessor GainProcessor => _gainProcessor;

    public event Action<int, ChannelState>? StateChanged;
    public event Action<int, float, float>? LevelsUpdated;

    public ChannelPipeline(int channelIndex, AudioStreamConfig outputConfig, int sampleRate, Logger logger)
    {
        _channelIndex = channelIndex;
        _outputConfig = outputConfig;
        _logger = logger;
        _source = $"Ch{channelIndex + 1}";

        _gainProcessor = new GainProcessor(sampleRate);
        _inputMeter = new LevelMeter(sampleRate);
        _outputMeter = new LevelMeter(sampleRate);
        _jitterBuffer = new JitterBuffer();
    }

    public void SetInputConfig(AudioStreamConfig? config)
    {
        _inputConfig = config;
        if (config != null)
            _logger.Info($"Input SDP set: {config.MulticastAddress}:{config.Port}", _source);
        else
            _logger.Info("Input SDP cleared.", _source);
    }

    public void SetOutputConfig(AudioStreamConfig config)
    {
        _outputConfig = config;
    }

    public AudioStreamConfig GetOutputConfig() => _outputConfig;

    public void Start(IPAddress localAddress)
    {
        if (_processingTask != null) return;

        _processingCts = new CancellationTokenSource();

        // Start sender
        _sender = new Aes67Sender(_outputConfig, _logger);
        _sender.Start(localAddress);

        // Start receiver if input is configured
        if (_inputConfig != null)
        {
            _receiver = new Aes67Receiver(_inputConfig, _logger);
            _receiver.SamplesReceived += OnSamplesReceived;
            _receiver.StateChanged += OnReceiverStateChanged;
            _receiver.Start(localAddress);
        }
        else
        {
            UpdateState(ChannelState.Disconnected);
        }

        // Start processing loop (reads from jitter buffer, applies gain, sends)
        _processingTask = Task.Run(() => ProcessingLoop(_processingCts.Token), _processingCts.Token);

        _logger.Info("Pipeline started.", _source);
    }

    public void Stop()
    {
        _processingCts?.Cancel();
        try
        {
            _processingTask?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (AggregateException) { }

        if (_receiver != null)
        {
            _receiver.SamplesReceived -= OnSamplesReceived;
            _receiver.StateChanged -= OnReceiverStateChanged;
            _receiver.Stop();
            _receiver.Dispose();
            _receiver = null;
        }

        _sender?.Stop();
        _sender?.Dispose();
        _sender = null;

        _jitterBuffer.Reset();
        _inputMeter.Reset();
        _outputMeter.Reset();

        _processingTask = null;
        _processingCts?.Dispose();
        _processingCts = null;

        UpdateState(ChannelState.Disconnected);
        _logger.Info("Pipeline stopped.", _source);
    }

    private void OnSamplesReceived(float[] samples, uint timestamp)
    {
        // Measure input level before gain
        _inputMeter.Process(samples);
        // Put into jitter buffer
        _jitterBuffer.Write(samples);
    }

    private void OnReceiverStateChanged(ChannelState newState)
    {
        UpdateState(newState);
    }

    private async Task ProcessingLoop(CancellationToken ct)
    {
        int samplesPerPacket = _outputConfig.SamplesPerPacket;
        double packetTimeMs = _outputConfig.PacketTime;

        var timer = System.Diagnostics.Stopwatch.StartNew();
        long ticksPerPacket = (long)(packetTimeMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long nextTick = timer.ElapsedTicks;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Wait for next packet time
                long now = timer.ElapsedTicks;
                if (now < nextTick)
                {
                    double waitMs = (nextTick - now) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (waitMs > 0.5)
                        await Task.Delay(TimeSpan.FromMilliseconds(waitMs * 0.8), ct);

                    while (timer.ElapsedTicks < nextTick && !ct.IsCancellationRequested) { }
                }

                nextTick += ticksPerPacket;

                // Catch up if significantly behind
                if (timer.ElapsedTicks - nextTick > ticksPerPacket * 10)
                    nextTick = timer.ElapsedTicks;

                // Read from jitter buffer
                var samples = _jitterBuffer.Read();
                float[] outputSamples;

                if (samples != null)
                {
                    outputSamples = new float[samples.Length];
                    Array.Copy(samples, outputSamples, samples.Length);
                }
                else
                {
                    // Silence on underrun
                    outputSamples = new float[samplesPerPacket];
                }

                // Apply gain with ramp
                _gainProcessor.Process(outputSamples);

                // Measure output level after gain
                _outputMeter.Process(outputSamples);

                // Send
                _sender?.EnqueueSamples(outputSamples);

                // Notify levels
                LevelsUpdated?.Invoke(_channelIndex, _inputMeter.PeakLevel, _outputMeter.PeakLevel);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                    _logger.Error($"Processing error: {ex.Message}", _source);
            }
        }
    }

    private void UpdateState(ChannelState newState)
    {
        if (_gainProcessor.Muted && newState == ChannelState.Receiving)
        {
            State = ChannelState.Muted;
        }
        else
        {
            State = newState;
        }
        StateChanged?.Invoke(_channelIndex, State);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
