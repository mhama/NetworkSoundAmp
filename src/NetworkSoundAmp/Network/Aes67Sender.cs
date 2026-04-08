using System.Net;
using System.Net.Sockets;
using NetworkSoundAmp.Models;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.Network;

/// <summary>
/// Sends AES67 RTP multicast audio stream for a single channel.
/// Handles encoding float samples to the configured format and transmitting at the correct packet rate.
/// </summary>
public class Aes67Sender : IDisposable
{
    private readonly AudioStreamConfig _config;
    private readonly Logger _logger;
    private readonly RtpPacketBuilder _packetBuilder;
    private readonly string _source;

    private UdpClient? _udpClient;
    private IPEndPoint? _remoteEndPoint;
    private CancellationTokenSource? _cts;
    private Task? _sendTask;
    private bool _disposed;

    private readonly object _bufferLock = new();
    private readonly Queue<float[]> _sendQueue = new();
    private const int MaxQueueSize = 100;

    public bool IsRunning => _sendTask != null && !_sendTask.IsCompleted;

    public Aes67Sender(AudioStreamConfig config, Logger logger)
    {
        _config = config;
        _logger = logger;
        _source = $"Tx{_config.StreamId + 1}";
        _packetBuilder = new RtpPacketBuilder(_config.SSRC, _config.PayloadType, _config.SamplesPerPacket);
    }

    public void Start(IPAddress localAddress)
    {
        if (IsRunning) return;

        try
        {
            _cts = new CancellationTokenSource();
            _remoteEndPoint = new IPEndPoint(_config.GetMulticastIPAddress(), _config.Port);

            _udpClient = new UdpClient();
            _udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udpClient.Client.Bind(new IPEndPoint(localAddress, 0));
            _udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, _config.TTL);
            _udpClient.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface,
                localAddress.GetAddressBytes());

            _logger.Info($"Sender started: {_config.MulticastAddress}:{_config.Port}", _source);

            _sendTask = Task.Run(() => SendLoop(_cts.Token), _cts.Token);
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to start sender: {ex.Message}", _source);
            Cleanup();
        }
    }

    public void Stop()
    {
        if (!IsRunning) return;

        _logger.Info("Stopping sender.", _source);
        _cts?.Cancel();

        try
        {
            _sendTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException) { }

        Cleanup();
        _logger.Info("Sender stopped.", _source);
    }

    public void EnqueueSamples(float[] samples)
    {
        lock (_bufferLock)
        {
            if (_sendQueue.Count < MaxQueueSize)
                _sendQueue.Enqueue(samples);
        }
    }

    private async Task SendLoop(CancellationToken ct)
    {
        var packetBuffer = new byte[12 + _config.PayloadBytesPerPacket];
        var payloadBuffer = new byte[_config.PayloadBytesPerPacket];
        int samplesPerPacket = _config.SamplesPerPacket;
        double packetIntervalMs = _config.PacketTime;

        var timer = System.Diagnostics.Stopwatch.StartNew();
        long nextSendTick = timer.ElapsedTicks;
        long ticksPerPacket = (long)(packetIntervalMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Wait until next packet time
                long now = timer.ElapsedTicks;
                if (now < nextSendTick)
                {
                    double waitMs = (nextSendTick - now) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (waitMs > 0.1)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(waitMs, packetIntervalMs)), ct);
                    }
                    else
                    {
                        // Spin-wait for sub-ms precision
                        while (timer.ElapsedTicks < nextSendTick && !ct.IsCancellationRequested) { }
                    }
                }

                nextSendTick += ticksPerPacket;

                // If we're significantly behind, catch up
                if (timer.ElapsedTicks - nextSendTick > ticksPerPacket * 10)
                    nextSendTick = timer.ElapsedTicks;

                // Get samples from queue or generate silence
                float[]? samples = null;
                lock (_bufferLock)
                {
                    if (_sendQueue.Count > 0)
                        samples = _sendQueue.Dequeue();
                }

                // Encode samples to payload
                EncodeSamples(samples, samplesPerPacket, payloadBuffer);

                // Build RTP packet
                int packetSize = _packetBuilder.BuildPacket(payloadBuffer, _config.PayloadBytesPerPacket, packetBuffer);

                // Send
                await _udpClient!.SendAsync(packetBuffer, packetSize, _remoteEndPoint!, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _logger.Error($"Send error: {ex.Message}", _source);
                    await Task.Delay(100, ct);
                }
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _logger.Error($"Send error: {ex.Message}", _source);
                    await Task.Delay(10, ct);
                }
            }
        }
    }

    private void EncodeSamples(float[]? samples, int sampleCount, byte[] output)
    {
        int bytesPerSample = _config.BytesPerSample;

        for (int i = 0; i < sampleCount; i++)
        {
            float sample = (i < (samples?.Length ?? 0)) ? samples![i] : 0.0f;
            int pos = i * bytesPerSample;

            switch (bytesPerSample)
            {
                case 3: EncodeL24(sample, output, pos); break;
                case 2: EncodeL16(sample, output, pos); break;
                case 4: EncodeL32(sample, output, pos); break;
                default: EncodeL24(sample, output, pos); break;
            }
        }
    }

    private static void EncodeL24(float sample, byte[] data, int offset)
    {
        int value = (int)(Math.Clamp(sample, -1.0f, 1.0f) * 8388607.0f);
        data[offset] = (byte)((value >> 16) & 0xFF);
        data[offset + 1] = (byte)((value >> 8) & 0xFF);
        data[offset + 2] = (byte)(value & 0xFF);
    }

    private static void EncodeL16(float sample, byte[] data, int offset)
    {
        short value = (short)(Math.Clamp(sample, -1.0f, 1.0f) * 32767.0f);
        data[offset] = (byte)((value >> 8) & 0xFF);
        data[offset + 1] = (byte)(value & 0xFF);
    }

    private static void EncodeL32(float sample, byte[] data, int offset)
    {
        int value = (int)(Math.Clamp(sample, -1.0f, 1.0f) * 2147483647.0f);
        data[offset] = (byte)((value >> 24) & 0xFF);
        data[offset + 1] = (byte)((value >> 16) & 0xFF);
        data[offset + 2] = (byte)((value >> 8) & 0xFF);
        data[offset + 3] = (byte)(value & 0xFF);
    }

    private void Cleanup()
    {
        try
        {
            _udpClient?.Close();
            _udpClient?.Dispose();
            _udpClient = null;
        }
        catch { }

        _cts?.Dispose();
        _cts = null;
        _sendTask = null;

        lock (_bufferLock)
        {
            _sendQueue.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
