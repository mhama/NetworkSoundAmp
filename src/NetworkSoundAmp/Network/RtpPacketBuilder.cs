namespace NetworkSoundAmp.Network;

/// <summary>
/// Builds RTP packets for AES67 audio stream transmission.
/// </summary>
public class RtpPacketBuilder
{
    private ushort _sequenceNumber;
    private uint _timestamp;
    private readonly uint _ssrc;
    private readonly int _payloadType;
    private readonly int _samplesPerPacket;

    public RtpPacketBuilder(uint ssrc, int payloadType, int samplesPerPacket)
    {
        _ssrc = ssrc;
        _payloadType = payloadType;
        _samplesPerPacket = samplesPerPacket;
        _sequenceNumber = (ushort)Random.Shared.Next(0, ushort.MaxValue);
        _timestamp = (uint)Random.Shared.Next();
    }

    public int BuildPacket(byte[] payload, int payloadLength, byte[] outputBuffer)
    {
        const int headerSize = 12;
        int totalSize = headerSize + payloadLength;

        // Version=2, no padding, no extension, no CSRC
        outputBuffer[0] = 0x80;
        // Marker=0, payload type
        outputBuffer[1] = (byte)(_payloadType & 0x7F);
        // Sequence number
        outputBuffer[2] = (byte)((_sequenceNumber >> 8) & 0xFF);
        outputBuffer[3] = (byte)(_sequenceNumber & 0xFF);
        // Timestamp
        outputBuffer[4] = (byte)((_timestamp >> 24) & 0xFF);
        outputBuffer[5] = (byte)((_timestamp >> 16) & 0xFF);
        outputBuffer[6] = (byte)((_timestamp >> 8) & 0xFF);
        outputBuffer[7] = (byte)(_timestamp & 0xFF);
        // SSRC
        outputBuffer[8] = (byte)((_ssrc >> 24) & 0xFF);
        outputBuffer[9] = (byte)((_ssrc >> 16) & 0xFF);
        outputBuffer[10] = (byte)((_ssrc >> 8) & 0xFF);
        outputBuffer[11] = (byte)(_ssrc & 0xFF);

        // Copy payload
        Buffer.BlockCopy(payload, 0, outputBuffer, headerSize, payloadLength);

        _sequenceNumber++;
        _timestamp += (uint)_samplesPerPacket;

        return totalSize;
    }
}
