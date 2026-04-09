using System.Text;
using NetworkSoundAmp.Models;

namespace NetworkSoundAmp.Network;

/// <summary>
/// Generates SDP text for AES67 output streams.
/// Produces SDP compatible with Dante Controller AES67 import.
/// </summary>
public class SdpGenerator
{
    public string Generate(AudioStreamConfig config, string sessionName, string? originAddress = null)
    {
        var origin = originAddress ?? "0.0.0.0";
        var sessionId = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sessionVersion = sessionId;

        var sb = new StringBuilder();
        sb.AppendLine("v=0");
        sb.AppendLine($"o=- {sessionId} {sessionVersion} IN IP4 {origin}");
        sb.AppendLine($"s={sessionName}");
        sb.AppendLine($"c=IN IP4 {config.MulticastAddress}/{config.TTL}");
        sb.AppendLine("t=0 0");
        sb.AppendLine($"m=audio {config.Port} RTP/AVP {config.PayloadType}");
        sb.AppendLine($"a=rtpmap:{config.PayloadType} {config.EncodingName}/{config.SampleRate}/{config.ChannelCount}");
        sb.AppendLine($"a=ptime:{config.PacketTime.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        sb.AppendLine("a=recvonly");
        sb.AppendLine($"a=ts-refclk:ptp=IEEE1588-2008:00-00-00-00-00-00-00-00:0");
        sb.AppendLine("a=mediaclk:direct=0");

        return sb.ToString();
    }

    public string GenerateForOutput(AudioStreamConfig config, string streamName, string? localAddress = null)
    {
        var origin = localAddress ?? "0.0.0.0";
        var sessionId = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var sb = new StringBuilder();
        sb.AppendLine("v=0");
        sb.AppendLine($"o=- {sessionId} {sessionId} IN IP4 {origin}");
        sb.AppendLine($"s={streamName}");
        sb.AppendLine($"c=IN IP4 {config.MulticastAddress}/{config.TTL}");
        sb.AppendLine("t=0 0");
        sb.AppendLine($"m=audio {config.Port} RTP/AVP {config.PayloadType}");
        sb.AppendLine($"a=rtpmap:{config.PayloadType} {config.EncodingName}/{config.SampleRate}/{config.ChannelCount}");
        sb.AppendLine($"a=ptime:{config.PacketTime.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        sb.AppendLine("a=sendonly");
        sb.AppendLine($"a=ts-refclk:ptp=IEEE1588-2008:00-00-00-00-00-00-00-00:0");
        sb.AppendLine("a=mediaclk:direct=0");

        return sb.ToString();
    }

    public void SaveToFile(string sdpText, string filePath)
    {
        File.WriteAllText(filePath, sdpText);
    }
}
