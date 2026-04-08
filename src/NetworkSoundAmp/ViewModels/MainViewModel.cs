using System.Collections.ObjectModel;
using System.Net;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using NetworkSoundAmp.Audio;
using NetworkSoundAmp.Models;
using NetworkSoundAmp.Network;
using NetworkSoundAmp.Services;

namespace NetworkSoundAmp.ViewModels;

public class MainViewModel : ViewModelBase, IDisposable
{
    private readonly int _streamCount;
    private readonly Logger _logger;
    private readonly SettingsStore _settingsStore;
    private readonly SdpParser _sdpParser;
    private readonly SdpGenerator _sdpGenerator;
    private readonly NetworkInterfaceManager _nicManager;

    private readonly ChannelPipeline[] _pipelines;
    private readonly DispatcherTimer _uiUpdateTimer;

    private float _masterGain = 1.0f;
    private bool _isRunning;
    private NetworkInterfaceInfo? _selectedNic;
    private string _statusText = "Stopped";
    private bool _disposed;

    public ObservableCollection<ChannelViewModel> Channels { get; }
    public ObservableCollection<NetworkInterfaceInfo> NetworkInterfaces { get; } = new();
    public ObservableCollection<string> LogEntries { get; } = new();

    public float MasterGain
    {
        get => _masterGain;
        set
        {
            if (SetProperty(ref _masterGain, Math.Clamp(value, 0.0f, 1.0f)))
            {
                OnPropertyChanged(nameof(MasterGainPercent));
                ApplyMasterGain();
            }
        }
    }

    public int MasterGainPercent => (int)(_masterGain * 100);

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(IsStopped));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsStopped => !_isRunning;

    public NetworkInterfaceInfo? SelectedNic
    {
        get => _selectedNic;
        set => SetProperty(ref _selectedNic, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand LoadInputSdpCommand { get; }
    public ICommand ExportOutputSdpCommand { get; }
    public ICommand ExportAllOutputSdpCommand { get; }
    public ICommand CopyOutputSdpCommand { get; }
    public ICommand RefreshNicCommand { get; }

    public MainViewModel()
    {
        _streamCount = 4;
        _logger = new Logger();
        _settingsStore = new SettingsStore(_logger);
        _sdpParser = new SdpParser(_logger);
        _sdpGenerator = new SdpGenerator();
        _nicManager = new NetworkInterfaceManager(_logger);

        // Wire up logger to UI
        _logger.LogAdded += OnLogAdded;

        // Create channel view models
        Channels = new ObservableCollection<ChannelViewModel>();
        _pipelines = new ChannelPipeline[_streamCount];

        for (int i = 0; i < _streamCount; i++)
        {
            var channelVm = new ChannelViewModel(i);
            channelVm.GainChanged += OnChannelGainChanged;
            channelVm.MuteChanged += OnChannelMuteChanged;
            Channels.Add(channelVm);

            var outputConfig = AudioStreamConfig.CreateDefault(i);
            _pipelines[i] = new ChannelPipeline(i, outputConfig, outputConfig.SampleRate, _logger);
            _pipelines[i].StateChanged += OnPipelineStateChanged;
            _pipelines[i].LevelsUpdated += OnPipelineLevelsUpdated;
        }

        // Commands
        StartCommand = new RelayCommand(ExecuteStart, () => !IsRunning);
        StopCommand = new RelayCommand(ExecuteStop, () => IsRunning);
        LoadInputSdpCommand = new RelayCommand(ExecuteLoadInputSdp);
        ExportOutputSdpCommand = new RelayCommand(ExecuteExportOutputSdp);
        ExportAllOutputSdpCommand = new RelayCommand(ExecuteExportAllOutputSdp);
        CopyOutputSdpCommand = new RelayCommand(ExecuteCopyOutputSdp);
        RefreshNicCommand = new RelayCommand(_ => RefreshNetworkInterfaces());

        // UI update timer for levels
        _uiUpdateTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50) // 20 Hz UI update
        };
        _uiUpdateTimer.Tick += OnUiUpdateTick;

        // Load settings
        LoadSettings();
        RefreshNetworkInterfaces();

        _logger.Info("Application initialized.");
    }

    private void RefreshNetworkInterfaces()
    {
        NetworkInterfaces.Clear();
        foreach (var nic in _nicManager.GetAvailableInterfaces())
            NetworkInterfaces.Add(nic);

        if (SelectedNic == null && NetworkInterfaces.Count > 0)
            SelectedNic = NetworkInterfaces[0];
    }

    private void ExecuteStart()
    {
        if (IsRunning) return;

        try
        {
            var localAddress = SelectedNic?.Address ?? IPAddress.Any;
            _logger.Info($"Starting on {localAddress}...");

            for (int i = 0; i < _streamCount; i++)
            {
                _pipelines[i].Start(localAddress);
            }

            IsRunning = true;
            StatusText = $"Running on {localAddress}";
            _uiUpdateTimer.Start();
            _logger.Info("All pipelines started.");
            SaveSettings();
        }
        catch (Exception ex)
        {
            _logger.Error($"Start failed: {ex.Message}");
            StatusText = $"Start failed: {ex.Message}";
        }
    }

    private void ExecuteStop()
    {
        if (!IsRunning) return;

        _logger.Info("Stopping all pipelines...");
        _uiUpdateTimer.Stop();

        for (int i = 0; i < _streamCount; i++)
        {
            _pipelines[i].Stop();
            Channels[i].InputLevel = 0;
            Channels[i].OutputLevel = 0;
        }

        IsRunning = false;
        StatusText = "Stopped";
        _logger.Info("All pipelines stopped.");
        SaveSettings();
    }

    private void ExecuteLoadInputSdp(object? param)
    {
        if (param is not int channelIndex || channelIndex < 0 || channelIndex >= _streamCount)
            return;

        var dialog = new OpenFileDialog
        {
            Filter = "SDP files (*.sdp)|*.sdp|All files (*.*)|*.*",
            Title = $"Load Input SDP for Channel {channelIndex + 1}"
        };

        if (dialog.ShowDialog() == true)
        {
            LoadInputSdpFromFile(channelIndex, dialog.FileName);
        }
    }

    public void LoadInputSdpFromFile(int channelIndex, string filePath)
    {
        var config = _sdpParser.ParseFile(filePath, channelIndex);
        if (config != null)
        {
            _pipelines[channelIndex].SetInputConfig(config);
            Channels[channelIndex].InputSdpInfo = $"{config.MulticastAddress}:{config.Port} {config.EncodingName}/{config.SampleRate}";
            Channels[channelIndex].InputSdpContent = File.ReadAllText(filePath);

            if (IsRunning)
            {
                var localAddress = SelectedNic?.Address ?? IPAddress.Any;
                _pipelines[channelIndex].Stop();
                _pipelines[channelIndex].Start(localAddress);
            }

            _logger.Info($"Input SDP loaded for Ch{channelIndex + 1}: {filePath}");
            SaveSettings();
        }
        else
        {
            Channels[channelIndex].State = ChannelState.Error;
            Channels[channelIndex].InputSdpInfo = "SDP load failed";
        }
    }

    public void LoadInputSdpFromText(int channelIndex, string sdpText)
    {
        var config = _sdpParser.Parse(sdpText, channelIndex);
        if (config != null)
        {
            _pipelines[channelIndex].SetInputConfig(config);
            Channels[channelIndex].InputSdpInfo = $"{config.MulticastAddress}:{config.Port} {config.EncodingName}/{config.SampleRate}";
            Channels[channelIndex].InputSdpContent = sdpText;

            if (IsRunning)
            {
                var localAddress = SelectedNic?.Address ?? IPAddress.Any;
                _pipelines[channelIndex].Stop();
                _pipelines[channelIndex].Start(localAddress);
            }

            SaveSettings();
        }
        else
        {
            Channels[channelIndex].State = ChannelState.Error;
            Channels[channelIndex].InputSdpInfo = "SDP parse failed";
        }
    }

    private void ExecuteExportOutputSdp(object? param)
    {
        if (param is not int channelIndex || channelIndex < 0 || channelIndex >= _streamCount)
            return;

        var outputConfig = _pipelines[channelIndex].GetOutputConfig();
        var localAddr = SelectedNic?.Address?.ToString() ?? "0.0.0.0";
        var sdpText = _sdpGenerator.GenerateForOutput(outputConfig, $"NetworkSoundAmp-Out{channelIndex + 1}", localAddr);

        var dialog = new SaveFileDialog
        {
            Filter = "SDP files (*.sdp)|*.sdp|All files (*.*)|*.*",
            FileName = $"output_ch{channelIndex + 1}.sdp",
            Title = $"Export Output SDP for Channel {channelIndex + 1}"
        };

        if (dialog.ShowDialog() == true)
        {
            _sdpGenerator.SaveToFile(sdpText, dialog.FileName);
            _logger.Info($"Output SDP exported for Ch{channelIndex + 1}: {dialog.FileName}");
        }
    }

    private void ExecuteExportAllOutputSdp(object? param)
    {
        var saveDialog = new SaveFileDialog
        {
            Filter = "SDP files (*.sdp)|*.sdp",
            FileName = "output_ch1.sdp",
            Title = "Export All Output SDPs (saves ch1-ch4 to selected folder)"
        };

        if (saveDialog.ShowDialog() == true)
        {
            var folder = System.IO.Path.GetDirectoryName(saveDialog.FileName);
            if (folder == null) return;

            var localAddr = SelectedNic?.Address?.ToString() ?? "0.0.0.0";
            for (int i = 0; i < _streamCount; i++)
            {
                var outputConfig = _pipelines[i].GetOutputConfig();
                var sdpText = _sdpGenerator.GenerateForOutput(outputConfig, $"NetworkSoundAmp-Out{i + 1}", localAddr);
                var filePath = System.IO.Path.Combine(folder, $"output_ch{i + 1}.sdp");
                _sdpGenerator.SaveToFile(sdpText, filePath);
            }
            _logger.Info($"All output SDPs exported to {folder}");
        }
    }

    private void ExecuteCopyOutputSdp(object? param)
    {
        if (param is not int channelIndex || channelIndex < 0 || channelIndex >= _streamCount)
            return;

        var outputConfig = _pipelines[channelIndex].GetOutputConfig();
        var localAddr = SelectedNic?.Address?.ToString() ?? "0.0.0.0";
        var sdpText = _sdpGenerator.GenerateForOutput(outputConfig, $"NetworkSoundAmp-Out{channelIndex + 1}", localAddr);

        Clipboard.SetText(sdpText);
        _logger.Info($"Output SDP copied to clipboard for Ch{channelIndex + 1}");
        StatusText = $"Output SDP for Ch{channelIndex + 1} copied to clipboard";
    }

    private void OnChannelGainChanged(int channelIndex, float gain)
    {
        _pipelines[channelIndex].GainProcessor.ChannelGain = gain;
    }

    private void OnChannelMuteChanged(int channelIndex, bool muted)
    {
        _pipelines[channelIndex].GainProcessor.Muted = muted;
        if (muted)
            Channels[channelIndex].State = ChannelState.Muted;
    }

    private void ApplyMasterGain()
    {
        for (int i = 0; i < _streamCount; i++)
            _pipelines[i].GainProcessor.MasterGain = _masterGain;
    }

    private void OnPipelineStateChanged(int channelIndex, ChannelState state)
    {
        Application.Current?.Dispatcher?.BeginInvoke(() =>
        {
            if (channelIndex >= 0 && channelIndex < Channels.Count)
                Channels[channelIndex].State = state;
        });
    }

    private void OnPipelineLevelsUpdated(int channelIndex, float inputLevel, float outputLevel)
    {
        // Levels are read from the UI timer instead to reduce dispatcher overhead
    }

    private void OnUiUpdateTick(object? sender, EventArgs e)
    {
        for (int i = 0; i < _streamCount; i++)
        {
            Channels[i].InputLevel = _pipelines[i].InputLevel;
            Channels[i].OutputLevel = _pipelines[i].OutputLevel;
        }
    }

    private void OnLogAdded(LogEntry entry)
    {
        Application.Current?.Dispatcher?.BeginInvoke(() =>
        {
            LogEntries.Add(entry.ToString());
            while (LogEntries.Count > 500)
                LogEntries.RemoveAt(0);
        });
    }

    private void LoadSettings()
    {
        var settings = _settingsStore.Load();

        MasterGain = settings.MasterGain;

        for (int i = 0; i < Math.Min(_streamCount, settings.ChannelGains.Length); i++)
        {
            Channels[i].ChannelGain = settings.ChannelGains[i];
            _pipelines[i].GainProcessor.ChannelGain = settings.ChannelGains[i];
        }

        for (int i = 0; i < Math.Min(_streamCount, settings.ChannelMutes.Length); i++)
        {
            Channels[i].IsMuted = settings.ChannelMutes[i];
            _pipelines[i].GainProcessor.Muted = settings.ChannelMutes[i];
        }

        // Load input SDPs
        for (int i = 0; i < Math.Min(_streamCount, settings.InputSdpContents.Length); i++)
        {
            if (!string.IsNullOrEmpty(settings.InputSdpContents[i]))
            {
                LoadInputSdpFromText(i, settings.InputSdpContents[i]!);
            }
        }

        // Load output SDP settings
        for (int i = 0; i < Math.Min(_streamCount, settings.OutputSdpSettings.Length); i++)
        {
            var outSettings = settings.OutputSdpSettings[i];
            var config = _pipelines[i].GetOutputConfig();
            config.MulticastAddress = outSettings.MulticastAddress;
            config.Port = outSettings.Port;
            _pipelines[i].SetOutputConfig(config);
        }

        // Restore NIC selection
        if (!string.IsNullOrEmpty(settings.SelectedNetworkInterfaceId))
        {
            var nic = NetworkInterfaces.FirstOrDefault(n => n.Id == settings.SelectedNetworkInterfaceId);
            if (nic != null)
                SelectedNic = nic;
        }
    }

    public void SaveSettings()
    {
        var settings = new AppSettings
        {
            StreamCount = _streamCount,
            MasterGain = _masterGain,
            ChannelGains = Channels.Select(c => c.ChannelGain).ToArray(),
            ChannelMutes = Channels.Select(c => c.IsMuted).ToArray(),
            InputSdpContents = Channels.Select(c => c.InputSdpContent).ToArray(),
            SelectedNetworkInterfaceId = SelectedNic?.Id
        };

        // Save output settings
        var outputSettings = new OutputSdpSettings[_streamCount];
        for (int i = 0; i < _streamCount; i++)
        {
            var config = _pipelines[i].GetOutputConfig();
            outputSettings[i] = new OutputSdpSettings
            {
                MulticastAddress = config.MulticastAddress,
                Port = config.Port,
                StreamName = $"NetworkSoundAmp-Out{i + 1}"
            };
        }
        settings.OutputSdpSettings = outputSettings;

        _settingsStore.Save(settings);
    }

    public void SaveWindowState(double left, double top, double width, double height)
    {
        // Window state is saved as part of settings
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _uiUpdateTimer.Stop();

        if (IsRunning)
            ExecuteStop();

        for (int i = 0; i < _streamCount; i++)
        {
            _pipelines[i].StateChanged -= OnPipelineStateChanged;
            _pipelines[i].LevelsUpdated -= OnPipelineLevelsUpdated;
            _pipelines[i].Dispose();
        }

        _logger.LogAdded -= OnLogAdded;
        SaveSettings();
    }
}
