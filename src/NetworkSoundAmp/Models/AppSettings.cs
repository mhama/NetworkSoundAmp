namespace NetworkSoundAmp.Models;

public class AppSettings
{
    public int StreamCount { get; set; } = 4;
    public float MasterGain { get; set; } = 1.0f;
    public float[] ChannelGains { get; set; } = [1.0f, 1.0f, 1.0f, 1.0f];
    public bool[] ChannelMutes { get; set; } = [false, false, false, false];
    public string?[] InputSdpPaths { get; set; } = [null, null, null, null];
    public string?[] InputSdpContents { get; set; } = [null, null, null, null];
    public OutputSdpSettings[] OutputSdpSettings { get; set; } = CreateDefaultOutputSettings();
    public string? SelectedNetworkInterfaceId { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 900;
    public double WindowHeight { get; set; } = 600;

    private static OutputSdpSettings[] CreateDefaultOutputSettings()
    {
        var settings = new OutputSdpSettings[4];
        for (int i = 0; i < 4; i++)
        {
            settings[i] = new OutputSdpSettings
            {
                MulticastAddress = $"239.69.1.{i + 1}",
                Port = 5004 + (i * 2),
                StreamName = $"NetworkSoundAmp-Out{i + 1}"
            };
        }
        return settings;
    }
}

public class OutputSdpSettings
{
    public string MulticastAddress { get; set; } = "239.69.1.1";
    public int Port { get; set; } = 5004;
    public string StreamName { get; set; } = "NetworkSoundAmp-Out";
}
