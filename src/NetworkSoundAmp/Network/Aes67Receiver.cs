using System.Net;
using System.Net.Sockets;
using NetworkSoundAmp.Models;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.Network;

/// <summary>
/// Receives AES67 RTP multicast audio stream for a single channel.
/// Runs asynchronous receive loop on a background task.
/// </summary>
public class Aes67Receiver : IDisposable
{
    private readonly AudioStreamConfig _config;
    private readonly Logger _logger;
    private readonly RtpPacketParser _parser = new();
    private readonly string _source;

    private UdpClient? _udpClient;
    private CancellationTokenSource? _cts;
    private Task? _receiveTask;
    private bool _disposed;

    public event Action<float[], uint>? SamplesReceived;
    public event Action<ChannelState>? StateChanged;

    public bool IsRunning => _receiveTask != null && !_receiveTask.IsCompleted;

    public Aes67Receiver(AudioStreamConfig config, Logger logger)
    {
        _config = config;
        _logger = logger;
        _source = $"Rx{_config.StreamId + 1}";
    }

    public void Start(IPAddress localAddress)
    {
        if (IsRunning) return;

        try
        {
            _cts = new CancellationTokenSource();
            var multicastAddr = _config.GetMulticastIPAddress();

            _udpClient = new UdpClient();
            _udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udpClient.Client.Bind(new IPEndPoint(IPAddress.Any, _config.Port));
            _udpClient.JoinMulticastGroup(multicastAddr, localAddress);
            _udpClient.Client.ReceiveBufferSize = 1024 * 1024; // 1MB buffer

            StateChanged?.Invoke(ChannelState.Connecting);
            _logger.Info($"Receiver started on {_config.MulticastAddress}:{_config.Port}", _source);

            _receiveTask = Task.Run(() => ReceiveLoop(_cts.Token), _cts.Token);
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to start receiver: {ex.Message}", _source);
            StateChanged?.Invoke(ChannelState.Error);
            Cleanup();
        }
    }

    public void Stop()
    {
        if (!IsRunning) return;

        _logger.Info("Stopping receiver.", _source);
        _cts?.Cancel();

        try
        {
            _receiveTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException) { }

        Cleanup();
        StateChanged?.Invoke(ChannelState.Disconnected);
        _logger.Info("Receiver stopped.", _source);
    }

    private async Task ReceiveLoop(CancellationToken ct)
    {
        var buffer = new byte[2048];
        bool hasReceivedData = false;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await _udpClient!.ReceiveAsync(ct);
                var data = result.Buffer;
                int length = data.Length;

                if (_parser.TryParse(data, length, out var rtpPacket))
                {
                    if (!hasReceivedData)
                    {
                        hasReceivedData = true;
                        StateChanged?.Invoke(ChannelState.Receiving);
                        _logger.Info("Receiving audio data.", _source);
                    }

                    var samples = DecodeSamples(data, rtpPacket.PayloadOffset, rtpPacket.PayloadLength);
                    SamplesReceived?.Invoke(samples, rtpPacket.Timestamp);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (SocketException ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _logger.Error($"Socket error: {ex.Message}", _source);
                    StateChanged?.Invoke(ChannelState.Error);
                    await Task.Delay(1000, ct);
                }
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    _logger.Error($"Receive error: {ex.Message}", _source);
                    await Task.Delay(100, ct);
                }
            }
        }
    }

    private float[] DecodeSamples(byte[] data, int offset, int payloadLength)
    {
        int bytesPerSample = _config.BytesPerSample;
        int sampleCount = payloadLength / bytesPerSample;
        var samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            int pos = offset + (i * bytesPerSample);
            samples[i] = bytesPerSample switch
            {
                3 => DecodeL24(data, pos),
                2 => DecodeL16(data, pos),
                4 => DecodeL32(data, pos),
                _ => DecodeL24(data, pos)
            };
        }

        return samples;
    }

    private static float DecodeL24(byte[] data, int offset)
    {
        // L24: 24-bit signed integer, big-endian, network byte order
        int value = (data[offset] << 16) | (data[offset + 1] << 8) | data[offset + 2];
        // Sign-extend from 24-bit to 32-bit
        if ((value & 0x800000) != 0)
            value |= unchecked((int)0xFF000000);
        return value / 8388608.0f; // 2^23
    }

    private static float DecodeL16(byte[] data, int offset)
    {
        short value = (short)((data[offset] << 8) | data[offset + 1]);
        return value / 32768.0f;
    }

    private static float DecodeL32(byte[] data, int offset)
    {
        int value = (data[offset] << 24) | (data[offset + 1] << 16) |
                    (data[offset + 2] << 8) | data[offset + 3];
        return value / 2147483648.0f;
    }

    private void Cleanup()
    {
        try
        {
            if (_udpClient != null)
            {
                try
                {
                    _udpClient.DropMulticastGroup(_config.GetMulticastIPAddress());
                }
                catch { }
                _udpClient.Close();
                _udpClient.Dispose();
                _udpClient = null;
            }
        }
        catch { }

        _cts?.Dispose();
        _cts = null;
        _receiveTask = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        GC.SuppressFinalize(this);
    }
}
