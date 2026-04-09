using NetworkSoundAmp.Models;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.Network;

/// <summary>
/// Parses SDP (Session Description Protocol) text to extract AES67 stream configuration.
/// Supports standard AES67/Dante SDP attributes.
/// </summary>
public class SdpParser
{
    private readonly Logger _logger;

    public SdpParser(Logger logger)
    {
        _logger = logger;
    }

    public AudioStreamConfig? Parse(string sdpText, int streamId)
    {
        if (string.IsNullOrWhiteSpace(sdpText))
        {
            _logger.Error("SDP text is empty.", "SdpParser");
            return null;
        }

        try
        {
            var config = new AudioStreamConfig { StreamId = streamId };
            var lines = sdpText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

            foreach (var line in lines)
            {
                ParseLine(line.Trim(), config);
            }

            ValidateConfig(config);
            _logger.Info($"SDP parsed: {config.MulticastAddress}:{config.Port} " +
                         $"{config.EncodingName}/{config.SampleRate}/{config.ChannelCount}", "SdpParser");
            return config;
        }
        catch (Exception ex)
        {
            _logger.Error($"SDP parse failed: {ex.Message}", "SdpParser");
            return null;
        }
    }

    public AudioStreamConfig? ParseFile(string filePath, int streamId)
    {
        try
        {
            var sdpText = File.ReadAllText(filePath);
            return Parse(sdpText, streamId);
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to read SDP file '{filePath}': {ex.Message}", "SdpParser");
            return null;
        }
    }

    private void ParseLine(string line, AudioStreamConfig config)
    {
        // c=IN IP4 <multicast-address>/<ttl>
        if (line.StartsWith("c=IN IP4 "))
        {
            var parts = line["c=IN IP4 ".Length..].Split('/');
            config.MulticastAddress = parts[0].Trim();
            if (parts.Length > 1 && int.TryParse(parts[1].Trim(), out int ttl))
                config.TTL = ttl;
        }
        // m=audio <port> RTP/AVP <payload-type>
        else if (line.StartsWith("m=audio "))
        {
            var parts = line["m=audio ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 1 && int.TryParse(parts[0], out int port))
                config.Port = port;
            if (parts.Length >= 3 && int.TryParse(parts[2], out int pt))
                config.PayloadType = pt;
        }
        // a=rtpmap:<pt> <encoding>/<rate>/<channels>
        else if (line.StartsWith("a=rtpmap:"))
        {
            ParseRtpMap(line, config);
        }
        // a=ptime:<ms>
        else if (line.StartsWith("a=ptime:"))
        {
            if (double.TryParse(line["a=ptime:".Length..].Trim(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double ptime))
            {
                config.PacketTime = ptime;
            }
        }
        // a=source-filter: (for SSM)
        else if (line.StartsWith("a=source-filter:"))
        {
            // Optional: parse source-specific multicast filter
        }
    }

    private void ParseRtpMap(string line, AudioStreamConfig config)
    {
        // a=rtpmap:98 L24/48000/1
        var colonIdx = line.IndexOf(':');
        if (colonIdx < 0) return;

        var afterColon = line[(colonIdx + 1)..].Trim();
        var spaceIdx = afterColon.IndexOf(' ');
        if (spaceIdx < 0) return;

        var ptStr = afterColon[..spaceIdx];
        if (int.TryParse(ptStr, out int pt))
            config.PayloadType = pt;

        var encodingParts = afterColon[(spaceIdx + 1)..].Split('/');
        if (encodingParts.Length >= 1)
            config.EncodingName = encodingParts[0].Trim();
        if (encodingParts.Length >= 2 && int.TryParse(encodingParts[1].Trim(), out int rate))
            config.SampleRate = rate;
        if (encodingParts.Length >= 3 && int.TryParse(encodingParts[2].Trim(), out int ch))
            config.ChannelCount = ch;

        // Determine bits per sample from encoding name
        config.BitsPerSample = config.EncodingName.ToUpperInvariant() switch
        {
            "L24" => 24,
            "L16" => 16,
            "L32" => 32,
            _ => 24
        };
    }

    private void ValidateConfig(AudioStreamConfig config)
    {
        if (string.IsNullOrEmpty(config.MulticastAddress))
            throw new InvalidOperationException("No multicast address found in SDP.");
        if (config.Port <= 0)
            throw new InvalidOperationException("No valid port found in SDP.");
    }
}
