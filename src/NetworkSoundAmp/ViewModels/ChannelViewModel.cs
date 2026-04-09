using NetworkSoundAmp.Models;

namespace NetworkSoundAmp.ViewModels;

/// <summary>
/// ViewModel for a single channel strip in the UI.
/// Exposes gain, mute, levels, state for data binding.
/// </summary>
public class ChannelViewModel : ViewModelBase
{
    private readonly int _channelIndex;

    private float _channelGain = 1.0f;
    private bool _isMuted;
    private float _inputLevel;
    private float _outputLevel;
    private ChannelState _state = ChannelState.Disconnected;
    private string _inputSdpInfo = "No SDP loaded";
    private string? _inputSdpContent;

    public int ChannelIndex => _channelIndex;
    public string ChannelName => $"Channel {_channelIndex + 1}";
    public string ShortName => $"CH{_channelIndex + 1}";

    public float ChannelGain
    {
        get => _channelGain;
        set
        {
            if (SetProperty(ref _channelGain, Math.Clamp(value, 0.0f, 1.0f)))
                GainChanged?.Invoke(_channelIndex, _channelGain);
        }
    }

    public int ChannelGainPercent => (int)(_channelGain * 100);

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (SetProperty(ref _isMuted, value))
                MuteChanged?.Invoke(_channelIndex, _isMuted);
        }
    }

    public float InputLevel
    {
        get => _inputLevel;
        set => SetProperty(ref _inputLevel, value);
    }

    public float OutputLevel
    {
        get => _outputLevel;
        set => SetProperty(ref _outputLevel, value);
    }

    public ChannelState State
    {
        get => _state;
        set
        {
            if (SetProperty(ref _state, value))
                OnPropertyChanged(nameof(StateText));
        }
    }

    public string StateText => _state switch
    {
        ChannelState.Disconnected => "Disconnected",
        ChannelState.Connecting => "Connecting...",
        ChannelState.Receiving => "Receiving",
        ChannelState.Error => "Error",
        ChannelState.Muted => "Muted",
        _ => "Unknown"
    };

    public string InputSdpInfo
    {
        get => _inputSdpInfo;
        set => SetProperty(ref _inputSdpInfo, value);
    }

    public string? InputSdpContent
    {
        get => _inputSdpContent;
        set => SetProperty(ref _inputSdpContent, value);
    }

    public event Action<int, float>? GainChanged;
    public event Action<int, bool>? MuteChanged;

    public ChannelViewModel(int channelIndex)
    {
        _channelIndex = channelIndex;
    }
}
