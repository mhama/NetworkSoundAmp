using System.Net;

namespace NetworkSoundAmp.Models;

/// <summary>
/// Configuration for a single AES67 audio stream.
/// Designed to be config-driven for future extensibility.
/// </summary>
public class AudioStreamConfig
{
    public int StreamId { get; set; }
    public int ChannelCount { get; set; } = 1;
    public int SampleRate { get; set; } = 48000;
    public int PayloadType { get; set; } = 98;
    public double PacketTime { get; set; } = 1.0; // milliseconds
    public string MulticastAddress { get; set; } = "239.69.0.1";
    public int Port { get; set; } = 5004;
    public string EncodingName { get; set; } = "L24";
    public uint SSRC { get; set; }
    public int TTL { get; set; } = 32;
    public int BitsPerSample { get; set; } = 24;

    public int SamplesPerPacket => (int)(SampleRate * PacketTime / 1000.0) * ChannelCount;
    public int BytesPerSample => BitsPerSample / 8;
    public int PayloadBytesPerPacket => SamplesPerPacket * BytesPerSample;

    public IPAddress GetMulticastIPAddress() => IPAddress.Parse(MulticastAddress);

    public AudioStreamConfig Clone()
    {
        return (AudioStreamConfig)MemberwiseClone();
    }

    public static AudioStreamConfig CreateDefault(int streamId, int basePort = 5004)
    {
        return new AudioStreamConfig
        {
            StreamId = streamId,
            ChannelCount = 1,
            SampleRate = 48000,
            PayloadType = 98,
            PacketTime = 1.0,
            MulticastAddress = $"239.69.0.{streamId + 1}",
            Port = basePort + (streamId * 2),
            EncodingName = "L24",
            BitsPerSample = 24,
            SSRC = (uint)(0x10000000 + streamId),
            TTL = 32
        };
    }
}
