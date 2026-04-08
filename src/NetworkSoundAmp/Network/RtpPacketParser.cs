namespace NetworkSoundAmp.Network;

/// <summary>
/// Parses RTP packets per RFC 3550.
/// Extracts header fields and audio payload.
/// </summary>
public class RtpPacketParser
{
    public const int MinHeaderSize = 12;

    public bool TryParse(byte[] data, int length, out RtpPacket packet)
    {
        packet = default;

        if (length < MinHeaderSize)
            return false;

        int version = (data[0] >> 6) & 0x03;
        if (version != 2)
            return false;

        bool padding = ((data[0] >> 5) & 0x01) != 0;
        bool extension = ((data[0] >> 4) & 0x01) != 0;
        int csrcCount = data[0] & 0x0F;

        bool marker = ((data[1] >> 7) & 0x01) != 0;
        int payloadType = data[1] & 0x7F;

        ushort sequenceNumber = (ushort)((data[2] << 8) | data[3]);
        uint timestamp = (uint)((data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7]);
        uint ssrc = (uint)((data[8] << 24) | (data[9] << 16) | (data[10] << 8) | data[11]);

        int headerSize = MinHeaderSize + (csrcCount * 4);

        if (extension)
        {
            if (length < headerSize + 4)
                return false;
            int extLength = (data[headerSize + 2] << 8) | data[headerSize + 3];
            headerSize += 4 + (extLength * 4);
        }

        if (headerSize >= length)
            return false;

        int payloadLength = length - headerSize;

        if (padding)
        {
            int paddingLength = data[length - 1];
            payloadLength -= paddingLength;
            if (payloadLength < 0)
                return false;
        }

        packet = new RtpPacket
        {
            Version = version,
            Marker = marker,
            PayloadType = payloadType,
            SequenceNumber = sequenceNumber,
            Timestamp = timestamp,
            SSRC = ssrc,
            PayloadOffset = headerSize,
            PayloadLength = payloadLength
        };

        return true;
    }
}

public struct RtpPacket
{
    public int Version;
    public bool Marker;
    public int PayloadType;
    public ushort SequenceNumber;
    public uint Timestamp;
    public uint SSRC;
    public int PayloadOffset;
    public int PayloadLength;
}
