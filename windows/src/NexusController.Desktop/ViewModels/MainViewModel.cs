using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using QRCoder;
using NexusController.Core.Diagnostics;
using NexusController.Core.Engine;
using NexusController.Core.Models;
using NexusController.Core.Networking;
using NexusController.Core.Profiles;
using NexusController.Core.Protocol;
using NexusController.Core.Security;
using NexusController.Core.VirtualGamepad;
using NexusController.Desktop.Services;
using NexusController.Desktop.Themes;
using NexusController.VirtualGamepad;

namespace NexusController.Desktop.ViewModels;

public sealed class SlotDisplayItem : ObservableObject
{
    private static readonly Brush GreenBadgeBg = new SolidColorBrush(Color.FromRgb(0x0D, 0x2B, 0x22));
    private static readonly Brush GreenBadgeFg = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush AmberBadgeBg = new SolidColorBrush(Color.FromRgb(0x33, 0x24, 0x0A));
    private static readonly Brush AmberBadgeFg = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly Brush CyanBadgeBg = new SolidColorBrush(Color.FromRgb(0x0D, 0x26, 0x36));
    private static readonly Brush CyanBadgeFg = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly Brush RedBadgeBg = new SolidColorBrush(Color.FromRgb(0x36, 0x12, 0x16));
    private static readonly Brush RedBadgeFg = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly Brush GrayBadgeBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x2B));
    private static readonly Brush GrayBadgeFg = new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF));

    public int SlotIndex { get; init; }
    public string SlotTitle => $"Slot {SlotIndex + 1}";

    private SlotConnectionStatus _status = SlotConnectionStatus.Disconnected;
    public SlotConnectionStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusLabel));
                OnPropertyChanged(nameof(StatusGlyph));
                OnPropertyChanged(nameof(StatusBadgeBackground));
                OnPropertyChanged(nameof(StatusBadgeForeground));
                OnPropertyChanged(nameof(IsTimedOut));
                OnPropertyChanged(nameof(CanReconnect));
            }
        }
    }

    private string _deviceId = string.Empty;
    public string DeviceId { get => _deviceId; set { if (SetProperty(ref _deviceId, value)) OnPropertyChanged(nameof(HasAssignedDevice)); } }
    public bool HasAssignedDevice => !string.IsNullOrWhiteSpace(DeviceId);

    private string _deviceModel = string.Empty;
    public string DeviceModel { get => _deviceModel; set => SetProperty(ref _deviceModel, value); }

    private string _deviceName = "Available Slot";
    public string DeviceName { get => _deviceName; set => SetProperty(ref _deviceName, value); }

    private string _remoteIp = "—";
    public string RemoteIp { get => _remoteIp; set => SetProperty(ref _remoteIp, value); }

    private bool _isPairedDevice;
    public bool IsPairedDevice { get => _isPairedDevice; set { if (SetProperty(ref _isPairedDevice, value)) OnPropertyChanged(nameof(PairedStatusText)); } }
    public string PairedStatusText => IsPairedDevice ? "Paired (Trusted)" : "Unpaired";

    private bool _isVirtualGamepadActive;
    public bool IsVirtualGamepadActive { get => _isVirtualGamepadActive; set { if (SetProperty(ref _isVirtualGamepadActive, value)) OnPropertyChanged(nameof(VirtualSlotText)); } }
    public string VirtualSlotText => IsVirtualGamepadActive ? $"Xbox 360 Slot {SlotIndex + 1} Active" : "Inactive";

    private string _virtualGamepadNote = "Connect another device";
    public string VirtualGamepadNote { get => _virtualGamepadNote; set => SetProperty(ref _virtualGamepadNote, value); }

    private double _packetsPerSecond;
    public double PacketsPerSecond { get => _packetsPerSecond; set => SetProperty(ref _packetsPerSecond, value); }

    private double _packetLossPercent;
    public double PacketLossPercent { get => _packetLossPercent; set => SetProperty(ref _packetLossPercent, value); }

    private long _packetsReceived;
    public long PacketsReceived { get => _packetsReceived; set => SetProperty(ref _packetsReceived, value); }

    private long _stalePacketsRejected;
    public long StalePacketsRejected { get => _stalePacketsRejected; set => SetProperty(ref _stalePacketsRejected, value); }

    private uint _lastSequenceNumber;
    public uint LastSequenceNumber { get => _lastSequenceNumber; set => SetProperty(ref _lastSequenceNumber, value); }

    private byte _lastLargeMotor;
    public byte LastLargeMotor { get => _lastLargeMotor; set => SetProperty(ref _lastLargeMotor, value); }

    private byte _lastSmallMotor;
    public byte LastSmallMotor { get => _lastSmallMotor; set => SetProperty(ref _lastSmallMotor, value); }

    private string _lastCommunicationText = "Never";
    public string LastCommunicationText { get => _lastCommunicationText; set => SetProperty(ref _lastCommunicationText, value); }

    private string _lastErrorMessage = string.Empty;
    public string LastErrorMessage { get => _lastErrorMessage; set => SetProperty(ref _lastErrorMessage, value); }

    private Xbox360ReportState _currentState = Xbox360ReportState.Neutral;
    public Xbox360ReportState CurrentState { get => _currentState; set => SetProperty(ref _currentState, value); }

    public bool IsTimedOut => Status == SlotConnectionStatus.TimedOut;
    public bool CanReconnect => HasAssignedDevice && Status is SlotConnectionStatus.TimedOut or SlotConnectionStatus.Disconnected or SlotConnectionStatus.ConnectionError;

    public string StatusLabel => Status switch
    {
        SlotConnectionStatus.Connected => "Connected",
        SlotConnectionStatus.Connecting => "Connecting",
        SlotConnectionStatus.PairingRequired => "Pairing Required",
        SlotConnectionStatus.TimedOut => "Timed Out",
        SlotConnectionStatus.Reconnecting => "Reconnecting",
        SlotConnectionStatus.DriverUnavailable => "Driver Unavailable",
        SlotConnectionStatus.ConnectionError => "Connection Error",
        _ => HasAssignedDevice ? "Disconnected" : "Available"
    };

    public string StatusGlyph => Status switch
    {
        SlotConnectionStatus.Connected => "●",
        SlotConnectionStatus.Connecting => "◌",
        SlotConnectionStatus.PairingRequired => "◈",
        SlotConnectionStatus.TimedOut => "▲",
        SlotConnectionStatus.Reconnecting => "↻",
        SlotConnectionStatus.DriverUnavailable => "✕",
        SlotConnectionStatus.ConnectionError => "!",
        _ => "○"
    };

    public Brush StatusBadgeBackground => Status switch
    {
        SlotConnectionStatus.Connected => GreenBadgeBg,
        SlotConnectionStatus.TimedOut or SlotConnectionStatus.PairingRequired => AmberBadgeBg,
        SlotConnectionStatus.Connecting or SlotConnectionStatus.Reconnecting => CyanBadgeBg,
        SlotConnectionStatus.ConnectionError or SlotConnectionStatus.DriverUnavailable => RedBadgeBg,
        _ => GrayBadgeBg
    };

    public Brush StatusBadgeForeground => Status switch
    {
        SlotConnectionStatus.Connected => GreenBadgeFg,
        SlotConnectionStatus.TimedOut or SlotConnectionStatus.PairingRequired => AmberBadgeFg,
        SlotConnectionStatus.Connecting or SlotConnectionStatus.Reconnecting => CyanBadgeFg,
        SlotConnectionStatus.ConnectionError or SlotConnectionStatus.DriverUnavailable => RedBadgeFg,
        _ => GrayBadgeFg
    };

    public void UpdateFrom(ControllerSlotSnapshot snapshot)
    {
        DeviceId = snapshot.DeviceId;
        DeviceModel = string.IsNullOrWhiteSpace(snapshot.DeviceModel) ? "Android Device" : snapshot.DeviceModel;
        DeviceName = string.IsNullOrWhiteSpace(snapshot.DisplayName) ? "Available Slot" : snapshot.DisplayName;
        Status = snapshot.Status;
        RemoteIp = string.IsNullOrWhiteSpace(snapshot.RemoteIp) ? "—" : snapshot.RemoteIp;
        IsPairedDevice = snapshot.IsPairedDevice;
        IsVirtualGamepadActive = snapshot.IsVirtualGamepadActive;
        VirtualGamepadNote = string.IsNullOrWhiteSpace(snapshot.VirtualGamepadNote)
            ? "Connect another device"
            : snapshot.VirtualGamepadNote;
        PacketsPerSecond = snapshot.PacketsPerSecond;
        PacketLossPercent = snapshot.PacketLossPercent;
        PacketsReceived = snapshot.PacketsReceived;
        StalePacketsRejected = snapshot.StalePacketsRejected;
        LastSequenceNumber = snapshot.LastSequenceNumber;
        LastLargeMotor = snapshot.LastLargeMotor;
        LastSmallMotor = snapshot.LastSmallMotor;
        LastErrorMessage = snapshot.LastErrorMessage;
        LastCommunicationText = snapshot.LastSuccessfulCommunicationUtc.HasValue
            ? snapshot.LastSuccessfulCommunicationUtc.Value.ToLocalTime().ToString("HH:mm:ss")
            : "Never";
        CurrentState = snapshot.CurrentState;
    }
}

public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DiagnosticLog _log;
    private readonly PairingPinManager _pinManager;
    private readonly JsonTrustedDeviceStore _trustedStore;
    private readonly JsonProfileStore _profileStore;
    private readonly JsonAppSettingsStore _settingsStore;
    private readonly IVirtualGamepadProvider _gamepadProvider;
    private readonly ControllerEngine _engine;
    private readonly NexusNetworkHost _networkHost;
    private readonly DispatcherTimer _qrCountdownTimer;

    private string _selectedSection = "Overview";
    private int _selectedMonitorSlotIndex;
    private string _pairingPin;
    private VirtualGamepadAvailability _driverAvailability;
    private string _hostAddressesDisplay;
    private string _connectionSummary = "Listening on LAN · 0 Connected";
    private int _connectedDeviceCount;
    private double _aggregatePacketRate;
    private double _aggregatePacketLoss;
    private string _firewallStatusText = string.Empty;
    private string _statusBannerText = string.Empty;

    // Optional QR pairing state
    private bool _isQrPanelVisible;
    private BitmapImage? _qrCodeImage;
    private string _qrPayloadJson = string.Empty;
    private string _qrStatusText = "Click 'Show QR Code' to generate a temporary pairing QR (2 min validity).";
    private bool _isQrExpired;

    // Rename & Details state
    private SlotDisplayItem? _selectedDeviceDetails;
    private int _renamingSlotIndex = -1;
    private string _renameDraft = string.Empty;

    // Profile state
    private ControllerProfile _activeProfile;
    private ControllerProfile? _selectedProfileItem;
    private string _newProfileName = string.Empty;

    // Sensitivity editor state
    private bool _editingRightStick;
    private StickSensitivityConfig _editingStickConfig = new();
    private double _liveStickMagnitude;

    // Haptics state
    private byte _testLargeMotor = 180;
    private byte _testSmallMotor = 120;
    private bool _pcRumbleForwarding = true;

    // Appearance state
    private string _selectedThemeName = "Midnight";
    private string _customAccentHex = "#10B981";

    // Settings state
    private int _watchdogTimeoutMs = 1500;
    private bool _autoReconnectEnabled = true;
    private bool _startWithWindows;
    private bool _hasCompletedOnboarding;
    private bool _isOnboardingVisible;
    private string _videoTutorialUrl = DesktopSystemService.DefaultVideoTutorialUrl;

    public ObservableCollection<SlotDisplayItem> Slots { get; } = new();
    public ObservableCollection<TrustedDeviceRecord> TrustedDevices { get; } = new();
    public ObservableCollection<DiagnosticEntry> DiagnosticEntries { get; } = new();
    public ObservableCollection<ControllerProfile> Profiles { get; } = new();
    public ObservableCollection<string> NetworkAdapters { get; } = new();
    public IReadOnlyList<AppThemePreset> ThemePresets => ThemeManager.Presets;

    public string AppVersion => DesktopSystemService.GetAppVersion();
    public string CopyrightNotice => $"© {DateTime.Now.Year} CodeSpecter. All rights reserved.";
    public string CompanyWebsiteDisplay => "codespecters.com";
    public string PortfolioWebsiteDisplay => "eh.codespecters.com";

    public string SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (SetProperty(ref _selectedSection, value))
            {
                OnPropertyChanged(nameof(IsOverviewVisible));
                OnPropertyChanged(nameof(IsDevicesVisible));
                OnPropertyChanged(nameof(IsMonitorVisible));
                OnPropertyChanged(nameof(IsHowToConnectVisible));
                OnPropertyChanged(nameof(IsProfilesVisible));
                OnPropertyChanged(nameof(IsSensitivityVisible));
                OnPropertyChanged(nameof(IsHapticsVisible));
                OnPropertyChanged(nameof(IsAppearanceVisible));
                OnPropertyChanged(nameof(IsNetworkVisible));
                OnPropertyChanged(nameof(IsDiagnosticsVisible));
                OnPropertyChanged(nameof(IsSettingsVisible));
                OnPropertyChanged(nameof(IsAboutVisible));
            }
        }
    }

    public Visibility IsOverviewVisible => SelectedSection == "Overview" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsDevicesVisible => SelectedSection == "Devices" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsMonitorVisible => SelectedSection == "ControllerMonitor" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsHowToConnectVisible => SelectedSection == "HowToConnect" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsProfilesVisible => SelectedSection == "Profiles" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsSensitivityVisible => SelectedSection == "Sensitivity" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsHapticsVisible => SelectedSection == "Haptics" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsAppearanceVisible => SelectedSection == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsNetworkVisible => SelectedSection == "Network" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsDiagnosticsVisible => SelectedSection == "Diagnostics" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsSettingsVisible => SelectedSection == "Settings" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsAboutVisible => SelectedSection == "About" ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OnboardingOverlayVisibility => _isOnboardingVisible ? Visibility.Visible : Visibility.Collapsed;

    public string PairingPin { get => _pairingPin; set => SetProperty(ref _pairingPin, value); }
    public string HostAddressesDisplay { get => _hostAddressesDisplay; set => SetProperty(ref _hostAddressesDisplay, value); }
    public string ConnectionSummary { get => _connectionSummary; set => SetProperty(ref _connectionSummary, value); }
    public int ConnectedDeviceCount { get => _connectedDeviceCount; set => SetProperty(ref _connectedDeviceCount, value); }
    public double AggregatePacketRate { get => _aggregatePacketRate; set => SetProperty(ref _aggregatePacketRate, value); }
    public double AggregatePacketLoss { get => _aggregatePacketLoss; set => SetProperty(ref _aggregatePacketLoss, value); }
    public string FirewallStatusText { get => _firewallStatusText; set => SetProperty(ref _firewallStatusText, value); }
    public string StatusBannerText { get => _statusBannerText; set => SetProperty(ref _statusBannerText, value); }

    public bool IsQrPanelVisible
    {
        get => _isQrPanelVisible;
        set
        {
            if (SetProperty(ref _isQrPanelVisible, value))
            {
                OnPropertyChanged(nameof(QrPanelButtonLabel));
                if (value)
                {
                    GenerateOrRefreshQrCode();
                    _qrCountdownTimer.Start();
                }
                else
                {
                    _qrCountdownTimer.Stop();
                }
            }
        }
    }

    public string QrPanelButtonLabel => IsQrPanelVisible ? "Hide QR Code" : "Pair with QR Code";
    public BitmapImage? QrCodeImage { get => _qrCodeImage; private set => SetProperty(ref _qrCodeImage, value); }
    public string QrStatusText { get => _qrStatusText; private set => SetProperty(ref _qrStatusText, value); }
    public bool IsQrExpired { get => _isQrExpired; private set => SetProperty(ref _isQrExpired, value); }

    public VirtualGamepadAvailability DriverAvailability
    {
        get => _driverAvailability;
        private set
        {
            if (SetProperty(ref _driverAvailability, value))
            {
                OnPropertyChanged(nameof(DriverBadgeText));
                OnPropertyChanged(nameof(IsDriverAvailable));
            }
        }
    }

    public bool IsDriverAvailable => DriverAvailability.IsAvailable;
    public string DriverBadgeText => DriverAvailability.IsAvailable ? "Xbox 360 Virtual Driver Ready" : $"Unavailable ({DriverAvailability.Status})";

    public int SelectedMonitorSlotIndex
    {
        get => _selectedMonitorSlotIndex;
        set
        {
            if (SetProperty(ref _selectedMonitorSlotIndex, value))
            {
                OnPropertyChanged(nameof(SelectedMonitorSlot));
            }
        }
    }

    public SlotDisplayItem SelectedMonitorSlot => Slots[Math.Clamp(SelectedMonitorSlotIndex, 0, Slots.Count - 1)];

    public SlotDisplayItem? SelectedDeviceDetails { get => _selectedDeviceDetails; set => SetProperty(ref _selectedDeviceDetails, value); }
    public bool IsRenamingDevice => _renamingSlotIndex >= 0;
    public string RenameDraft { get => _renameDraft; set => SetProperty(ref _renameDraft, value); }

    public ControllerProfile ActiveProfile
    {
        get => _activeProfile;
        set
        {
            if (SetProperty(ref _activeProfile, value))
            {
                LoadStickConfigIntoEditor();
            }
        }
    }

    public ControllerProfile? SelectedProfileItem
    {
        get => _selectedProfileItem;
        set => SetProperty(ref _selectedProfileItem, value);
    }

    public string NewProfileName { get => _newProfileName; set => SetProperty(ref _newProfileName, value); }

    public bool EditingRightStick
    {
        get => _editingRightStick;
        set
        {
            if (SetProperty(ref _editingRightStick, value))
            {
                LoadStickConfigIntoEditor();
                OnPropertyChanged(nameof(EditingStickTitle));
            }
        }
    }

    public string EditingStickTitle => EditingRightStick ? "Right Analog Stick" : "Left Analog Stick";

    public StickSensitivityConfig EditingStickConfig
    {
        get => _editingStickConfig;
        set
        {
            if (SetProperty(ref _editingStickConfig, value))
            {
                OnPropertyChanged(nameof(StickSensXPercent));
                OnPropertyChanged(nameof(StickSensYPercent));
                OnPropertyChanged(nameof(StickDeadZonePercent));
                OnPropertyChanged(nameof(StickOuterDeadZonePercent));
                OnPropertyChanged(nameof(StickSmoothingPercent));
                OnPropertyChanged(nameof(StickCustomExponent));
                OnPropertyChanged(nameof(StickCurveIndex));
                OnPropertyChanged(nameof(StickInvertX));
                OnPropertyChanged(nameof(StickInvertY));
                OnPropertyChanged(nameof(StickModeIndex));
            }
        }
    }

    public double StickSensXPercent
    {
        get => Math.Round(EditingStickConfig.SensitivityX * 100.0, 0);
        set => UpdateStickConfig(EditingStickConfig with { SensitivityX = (float)Math.Clamp(value / 100.0, 0.0, 2.0) });
    }
    public double StickSensYPercent
    {
        get => Math.Round(EditingStickConfig.SensitivityY * 100.0, 0);
        set => UpdateStickConfig(EditingStickConfig with { SensitivityY = (float)Math.Clamp(value / 100.0, 0.0, 2.0) });
    }
    public double StickDeadZonePercent
    {
        get => Math.Round(EditingStickConfig.DeadZone * 100.0, 0);
        set => UpdateStickConfig(EditingStickConfig with { DeadZone = (float)Math.Clamp(value / 100.0, 0.0, 0.45) });
    }
    public double StickOuterDeadZonePercent
    {
        get => Math.Round(EditingStickConfig.OuterDeadZone * 100.0, 0);
        set => UpdateStickConfig(EditingStickConfig with { OuterDeadZone = (float)Math.Clamp(value / 100.0, 0.0, 0.35) });
    }
    public double StickSmoothingPercent
    {
        get => Math.Round(EditingStickConfig.Smoothing * 100.0, 0);
        set => UpdateStickConfig(EditingStickConfig with { Smoothing = (float)Math.Clamp(value / 100.0, 0.0, 0.90) });
    }
    public double StickCustomExponent
    {
        get => Math.Round(EditingStickConfig.CustomExponent, 2);
        set => UpdateStickConfig(EditingStickConfig with { CustomExponent = (float)Math.Clamp(value, 0.4, 3.5) });
    }
    public int StickCurveIndex
    {
        get => (int)EditingStickConfig.CurveType;
        set => UpdateStickConfig(EditingStickConfig with { CurveType = (ResponseCurveType)Math.Clamp(value, 0, 2) });
    }
    public bool StickInvertX
    {
        get => EditingStickConfig.InvertX;
        set => UpdateStickConfig(EditingStickConfig with { InvertX = value });
    }
    public bool StickInvertY
    {
        get => EditingStickConfig.InvertY;
        set => UpdateStickConfig(EditingStickConfig with { InvertY = value });
    }
    public int StickModeIndex
    {
        get => (int)EditingStickConfig.Mode;
        set => UpdateStickConfig(EditingStickConfig with { Mode = (JoystickMode)Math.Clamp(value, 0, 1) });
    }

    public double LiveStickMagnitude { get => _liveStickMagnitude; set => SetProperty(ref _liveStickMagnitude, value); }

    public byte TestLargeMotor { get => _testLargeMotor; set => SetProperty(ref _testLargeMotor, value); }
    public byte TestSmallMotor { get => _testSmallMotor; set => SetProperty(ref _testSmallMotor, value); }

    public bool PcRumbleForwarding
    {
        get => _pcRumbleForwarding;
        set
        {
            if (SetProperty(ref _pcRumbleForwarding, value))
            {
                _engine.PcRumbleForwardingEnabled = value;
                SaveCurrentSettings();
            }
        }
    }

    public string SelectedThemeName
    {
        get => _selectedThemeName;
        set
        {
            if (SetProperty(ref _selectedThemeName, value))
            {
                ThemeManager.ApplyTheme(value, null);
                var preset = ThemeManager.Presets.FirstOrDefault(p => p.Name == value);
                if (preset is not null)
                {
                    _customAccentHex = preset.Accent;
                    OnPropertyChanged(nameof(CustomAccentHex));
                }
                SaveCurrentSettings();
            }
        }
    }

    public string CustomAccentHex { get => _customAccentHex; set => SetProperty(ref _customAccentHex, value); }
    public string VideoTutorialUrl { get => _videoTutorialUrl; set => SetProperty(ref _videoTutorialUrl, value); }

    public int WatchdogTimeoutMs
    {
        get => _watchdogTimeoutMs;
        set
        {
            int clamped = Math.Clamp(value, 500, 10000);
            if (SetProperty(ref _watchdogTimeoutMs, clamped))
            {
                _engine.TimeoutMs = clamped;
                SaveCurrentSettings();
            }
        }
    }

    public bool AutoReconnectEnabled
    {
        get => _autoReconnectEnabled;
        set
        {
            if (SetProperty(ref _autoReconnectEnabled, value))
            {
                SaveCurrentSettings();
            }
        }
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (DesktopSystemService.SetStartWithWindows(value, out string err))
            {
                SetProperty(ref _startWithWindows, value);
                _log.Info("Settings", $"Start with Windows {(value ? "enabled" : "disabled")}.");
            }
            else
            {
                StatusBannerText = $"Could not update startup setting: {err}";
            }
        }
    }

    public string PortSummary =>
        $"Discovery UDP {NexusProtocolV1.DefaultDiscoveryPort}  ·  Pairing TCP {NexusProtocolV1.DefaultPairingTcpPort}  ·  Input UDP {NexusProtocolV1.DefaultInputUdpPort}";

    public RelayCommand NavigateCommand { get; }
    public RelayCommand RegeneratePinCommand { get; }
    public RelayCommand ToggleQrPanelCommand { get; }
    public RelayCommand RegenerateQrCommand { get; }
    public RelayCommand SaveQrImageCommand { get; }
    public RelayCommand RefreshDriverCommand { get; }
    public RelayCommand RunDiagnosticsCommand { get; }
    public RelayCommand RefreshNetworkCommand { get; }
    public RelayCommand CopyFirewallCommand { get; }
    public RelayCommand CopyDiagnosticsCommand { get; }

    public RelayCommand ReconnectSlotCommand { get; }
    public RelayCommand DisconnectSlotCommand { get; }
    public RelayCommand BeginRenameSlotCommand { get; }
    public RelayCommand ConfirmRenameSlotCommand { get; }
    public RelayCommand CancelRenameSlotCommand { get; }
    public RelayCommand ViewSlotDetailsCommand { get; }
    public RelayCommand SlotDiagnosticsCommand { get; }
    public RelayCommand RemoveSlotDeviceCommand { get; }
    public RelayCommand RevokeDeviceCommand { get; }

    public RelayCommand ActivateProfileCommand { get; }
    public RelayCommand CreateProfileCommand { get; }
    public RelayCommand DuplicateProfileCommand { get; }
    public RelayCommand DeleteProfileCommand { get; }
    public RelayCommand ImportProfileCommand { get; }
    public RelayCommand ExportProfileCommand { get; }

    public RelayCommand SelectStickSideCommand { get; }
    public RelayCommand ApplySensitivityPresetCommand { get; }
    public RelayCommand SaveSensitivityCommand { get; }

    public RelayCommand SendTestRumbleCommand { get; }
    public RelayCommand StopRumbleCommand { get; }

    public RelayCommand SelectThemeCommand { get; }
    public RelayCommand ApplyCustomAccentCommand { get; }
    public RelayCommand ResetSettingsCommand { get; }

    public RelayCommand OpenCompanyWebsiteCommand { get; }
    public RelayCommand OpenPortfolioWebsiteCommand { get; }
    public RelayCommand OpenVideoTutorialCommand { get; }
    public RelayCommand SaveVideoTutorialUrlCommand { get; }
    public RelayCommand OpenGitHubReleasesCommand { get; }
    public RelayCommand OpenAndroidDownloadPageCommand { get; }
    public RelayCommand CopyAndroidDownloadLinkCommand { get; }
    public RelayCommand OpenOnboardingCommand { get; }
    public RelayCommand DismissOnboardingCommand { get; }

    public MainViewModel(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _log = new DiagnosticLog();
        _pinManager = new PairingPinManager();
        _trustedStore = new JsonTrustedDeviceStore();
        _profileStore = new JsonProfileStore();
        _settingsStore = new JsonAppSettingsStore();
        _gamepadProvider = new ViGEmBusGamepadProvider();
        _engine = new ControllerEngine(_gamepadProvider, _trustedStore, _log);
        _networkHost = new NexusNetworkHost(_engine, _pinManager, _trustedStore, _log);
        _qrCountdownTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _qrCountdownTimer.Tick += (_, _) => RefreshQrCountdown();

        var settings = _settingsStore.Current;
        _watchdogTimeoutMs = Math.Clamp(settings.WatchdogTimeoutMs, 500, 10000);
        _engine.TimeoutMs = _watchdogTimeoutMs;
        _pcRumbleForwarding = settings.PcRumbleForwarding;
        _engine.PcRumbleForwardingEnabled = _pcRumbleForwarding;
        _autoReconnectEnabled = settings.AutoReconnectEnabled;
        _selectedThemeName = settings.ThemeName;
        _customAccentHex = settings.CustomAccentHex;
        _hasCompletedOnboarding = settings.HasCompletedOnboarding;
        _isOnboardingVisible = !settings.HasCompletedOnboarding;
        _videoTutorialUrl = string.IsNullOrWhiteSpace(settings.VideoTutorialUrl)
            ? DesktopSystemService.DefaultVideoTutorialUrl
            : settings.VideoTutorialUrl;
        _startWithWindows = DesktopSystemService.IsStartWithWindowsEnabled();
        ThemeManager.ApplyTheme(_selectedThemeName, _customAccentHex);

        _pairingPin = _pinManager.CurrentPin;
        _driverAvailability = _engine.ProviderAvailability;

        _activeProfile = _profileStore.GetById(settings.ActiveProfileId) ?? _profileStore.GetAll().First();
        _selectedProfileItem = _activeProfile;
        LoadStickConfigIntoEditor();

        var ips = NexusNetworkHost.GetLocalIpv4Addresses();
        _hostAddressesDisplay = ips.Count > 0 ? string.Join("  |  ", ips) : "127.0.0.1 (No LAN IPv4 detected)";

        for (int i = 0; i < ControllerEngine.MaxSlots; i++)
        {
            Slots.Add(new SlotDisplayItem { SlotIndex = i });
        }

        NavigateCommand = new RelayCommand(p => { if (p is string s) SelectedSection = s; });
        RegeneratePinCommand = new RelayCommand(_ => { PairingPin = _pinManager.Regenerate(); _log.Info("Security", "Pairing PIN regenerated."); });
        ToggleQrPanelCommand = new RelayCommand(_ => IsQrPanelVisible = !IsQrPanelVisible);
        RegenerateQrCommand = new RelayCommand(_ => GenerateOrRefreshQrCode());
        SaveQrImageCommand = new RelayCommand(_ => SaveQrCodePngToFile());
        RefreshDriverCommand = new RelayCommand(_ => RunDriverCheck());
        RunDiagnosticsCommand = new RelayCommand(_ => RunFullDiagnostics());
        RefreshNetworkCommand = new RelayCommand(_ => RefreshNetworkInfo());
        CopyFirewallCommand = new RelayCommand(_ =>
        {
            Clipboard.SetText("New-NetFirewallRule -DisplayName 'Controller (CodeSpecter)' -Direction Inbound -Protocol UDP -LocalPort 42810,42812 -Action Allow; New-NetFirewallRule -DisplayName 'Controller Pairing (CodeSpecter)' -Direction Inbound -Protocol TCP -LocalPort 42811 -Action Allow");
            StatusBannerText = "PowerShell firewall rule command copied to clipboard.";
        });
        CopyDiagnosticsCommand = new RelayCommand(_ =>
        {
            var lines = DiagnosticEntries.Select(e => $"[{e.TimestampUtc:HH:mm:ss}] {e.Level} [{e.Source}] {e.Message}");
            Clipboard.SetText(string.Join(Environment.NewLine, lines));
            StatusBannerText = "Diagnostics log copied to clipboard.";
        });

        ReconnectSlotCommand = new RelayCommand(p => { if (p is int idx) _engine.RequestReconnect(idx); });
        DisconnectSlotCommand = new RelayCommand(p => { if (p is int idx) _engine.DisconnectSlot(idx, "Disconnected by user"); });
        BeginRenameSlotCommand = new RelayCommand(p =>
        {
            if (p is int idx && idx >= 0 && idx < Slots.Count && Slots[idx].HasAssignedDevice)
            {
                _renamingSlotIndex = idx;
                RenameDraft = Slots[idx].DeviceName;
                OnPropertyChanged(nameof(IsRenamingDevice));
            }
        });
        ConfirmRenameSlotCommand = new RelayCommand(_ =>
        {
            if (_renamingSlotIndex >= 0 && !string.IsNullOrWhiteSpace(RenameDraft))
            {
                _engine.RenameSlotDevice(_renamingSlotIndex, RenameDraft);
                RefreshTrustedDevices();
            }
            _renamingSlotIndex = -1;
            OnPropertyChanged(nameof(IsRenamingDevice));
        });
        CancelRenameSlotCommand = new RelayCommand(_ =>
        {
            _renamingSlotIndex = -1;
            OnPropertyChanged(nameof(IsRenamingDevice));
        });
        ViewSlotDetailsCommand = new RelayCommand(p => { if (p is int idx && idx >= 0 && idx < Slots.Count) SelectedDeviceDetails = Slots[idx]; });
        SlotDiagnosticsCommand = new RelayCommand(p =>
        {
            if (p is int idx)
            {
                SelectedMonitorSlotIndex = idx;
                RunFullDiagnostics();
                SelectedSection = "Diagnostics";
            }
        });
        RemoveSlotDeviceCommand = new RelayCommand(p =>
        {
            if (p is int idx && idx >= 0 && idx < Slots.Count)
            {
                var slot = Slots[idx];
                if (!string.IsNullOrWhiteSpace(slot.DeviceId))
                {
                    _engine.RevokeDevice(slot.DeviceId);
                }
                else
                {
                    _engine.DisconnectSlot(idx, "Available Slot — Connect another device", clearSlot: true);
                }
                RefreshTrustedDevices();
                if (SelectedDeviceDetails?.SlotIndex == idx) SelectedDeviceDetails = null;
            }
        });
        RevokeDeviceCommand = new RelayCommand(p =>
        {
            if (p is string id)
            {
                _engine.RevokeDevice(id);
                RefreshTrustedDevices();
            }
        });

        ActivateProfileCommand = new RelayCommand(p =>
        {
            if (p is ControllerProfile prof)
            {
                ActiveProfile = prof;
                SaveCurrentSettings();
                _log.Info("Profiles", $"Activated profile '{prof.Name}'.");
            }
        });
        CreateProfileCommand = new RelayCommand(_ =>
        {
            string name = string.IsNullOrWhiteSpace(NewProfileName) ? $"Custom Profile {Profiles.Count + 1}" : NewProfileName.Trim();
            var created = new ControllerProfile { Name = name, Description = "Custom Controller profile" };
            _profileStore.Upsert(created);
            NewProfileName = string.Empty;
            RefreshProfiles();
            ActiveProfile = created;
            SaveCurrentSettings();
        });
        DuplicateProfileCommand = new RelayCommand(p =>
        {
            if (p is ControllerProfile prof)
            {
                var copy = _profileStore.Duplicate(prof.Id);
                RefreshProfiles();
                SelectedProfileItem = copy;
            }
        });
        DeleteProfileCommand = new RelayCommand(p =>
        {
            if (p is ControllerProfile prof && _profileStore.Delete(prof.Id))
            {
                RefreshProfiles();
                if (ActiveProfile.Id == prof.Id)
                {
                    ActiveProfile = Profiles.First();
                    SaveCurrentSettings();
                }
            }
        });
        ImportProfileCommand = new RelayCommand(_ =>
        {
            var dlg = new OpenFileDialog { Filter = "Controller Profile (*.json)|*.json" };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    var imported = _profileStore.ImportProfile(dlg.FileName);
                    RefreshProfiles();
                    ActiveProfile = imported;
                    StatusBannerText = $"Imported profile '{imported.Name}'.";
                }
                catch (Exception ex)
                {
                    StatusBannerText = $"Import failed: {ex.Message}";
                }
            }
        });
        ExportProfileCommand = new RelayCommand(p =>
        {
            if (p is not ControllerProfile prof) return;
            var dlg = new SaveFileDialog { FileName = $"{prof.Name}.json", Filter = "Controller Profile (*.json)|*.json" };
            if (dlg.ShowDialog() == true)
            {
                _profileStore.ExportProfile(prof.Id, dlg.FileName);
                StatusBannerText = $"Exported '{prof.Name}'.";
            }
        });

        SelectStickSideCommand = new RelayCommand(p => { EditingRightStick = string.Equals(p as string, "Right", StringComparison.OrdinalIgnoreCase); });
        ApplySensitivityPresetCommand = new RelayCommand(p =>
        {
            if (p is string kind && Enum.TryParse<SensitivityPresetKind>(kind, out var preset))
            {
                UpdateStickConfig(StickSensitivityConfig.FromPreset(preset));
            }
        });
        SaveSensitivityCommand = new RelayCommand(_ =>
        {
            var updated = EditingRightStick
                ? ActiveProfile with { RightStick = EditingStickConfig }
                : ActiveProfile with { LeftStick = EditingStickConfig };
            _profileStore.Upsert(updated);
            RefreshProfiles();
            ActiveProfile = _profileStore.GetById(updated.Id) ?? updated;
            StatusBannerText = $"Saved {EditingStickTitle} sensitivity to '{ActiveProfile.Name}'.";
        });

        SendTestRumbleCommand = new RelayCommand(_ =>
        {
            bool sent = _engine.TriggerTestRumble(SelectedMonitorSlotIndex, TestLargeMotor, TestSmallMotor);
            StatusBannerText = sent
                ? $"Sent test rumble (L:{TestLargeMotor}, R:{TestSmallMotor}) to Slot {SelectedMonitorSlotIndex + 1}."
                : $"Slot {SelectedMonitorSlotIndex + 1} has no connected phone to vibrate.";
        });
        StopRumbleCommand = new RelayCommand(_ =>
        {
            _engine.TriggerTestRumble(SelectedMonitorSlotIndex, 0, 0);
            StatusBannerText = "Stopped rumble.";
        });

        SelectThemeCommand = new RelayCommand(p => { if (p is string name) SelectedThemeName = name; });
        ApplyCustomAccentCommand = new RelayCommand(_ =>
        {
            if (ThemeManager.TryParseColor(CustomAccentHex, out Color _))
            {
                ThemeManager.ApplyTheme(SelectedThemeName, CustomAccentHex);
                SaveCurrentSettings();
                StatusBannerText = $"Applied custom accent {CustomAccentHex}.";
            }
            else
            {
                StatusBannerText = "Invalid hex color (use e.g. #10B981).";
            }
        });
        ResetSettingsCommand = new RelayCommand(_ =>
        {
            WatchdogTimeoutMs = 1500;
            PcRumbleForwarding = true;
            AutoReconnectEnabled = true;
            SelectedThemeName = "Midnight";
            StatusBannerText = "Settings restored to defaults.";
        });

        OpenCompanyWebsiteCommand = new RelayCommand(_ => OpenWebsite(DesktopSystemService.CompanyWebsiteUrl));
        OpenPortfolioWebsiteCommand = new RelayCommand(_ => OpenWebsite(DesktopSystemService.PortfolioWebsiteUrl));
        OpenVideoTutorialCommand = new RelayCommand(_ => OpenWebsite(VideoTutorialUrl));
        SaveVideoTutorialUrlCommand = new RelayCommand(_ =>
        {
            if (string.IsNullOrWhiteSpace(VideoTutorialUrl))
            {
                VideoTutorialUrl = DesktopSystemService.DefaultVideoTutorialUrl;
            }
            SaveCurrentSettings();
            StatusBannerText = "Video tutorial URL saved.";
        });
        OpenGitHubReleasesCommand = new RelayCommand(_ => OpenWebsite(DesktopSystemService.GitHubReleasesUrl));
        OpenAndroidDownloadPageCommand = new RelayCommand(_ => OpenWebsite(DesktopSystemService.AndroidWebGuideUrl));
        CopyAndroidDownloadLinkCommand = new RelayCommand(_ =>
        {
            Clipboard.SetText(DesktopSystemService.AndroidWebGuideUrl);
            StatusBannerText = $"Copied {DesktopSystemService.AndroidWebGuideUrl} to clipboard.";
        });
        OpenOnboardingCommand = new RelayCommand(_ =>
        {
            _isOnboardingVisible = true;
            OnPropertyChanged(nameof(OnboardingOverlayVisibility));
        });
        DismissOnboardingCommand = new RelayCommand(_ =>
        {
            _isOnboardingVisible = false;
            _hasCompletedOnboarding = true;
            OnPropertyChanged(nameof(OnboardingOverlayVisibility));
            SaveCurrentSettings();
        });

        _engine.SlotChanged += OnSlotChanged;
        _networkHost.TrustedDevicesChanged += () => _dispatcher.BeginInvoke(RefreshTrustedDevices);
        _log.EntryAdded += entry => _dispatcher.BeginInvoke(() =>
        {
            DiagnosticEntries.Insert(0, entry);
            while (DiagnosticEntries.Count > 250) DiagnosticEntries.RemoveAt(DiagnosticEntries.Count - 1);
        });

        RefreshTrustedDevices();
        RefreshProfiles();
        RefreshNetworkInfo();

        try
        {
            _networkHost.Start();
        }
        catch (Exception ex)
        {
            _log.Error("Network", $"Failed to bind network ports: {ex.Message}");
        }

        _log.Info("System", $"Controller (CodeSpecter v{AppVersion}) initialized. Driver status: {DriverAvailability.Status}");
    }

    private void OnSlotChanged(ControllerSlotSnapshot snapshot)
    {
        _dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            Slots[snapshot.SlotIndex].UpdateFrom(snapshot);

            var connected = Slots.Where(s => s.Status == SlotConnectionStatus.Connected).ToList();
            ConnectedDeviceCount = connected.Count;
            AggregatePacketRate = connected.Sum(s => s.PacketsPerSecond);
            AggregatePacketLoss = connected.Count > 0 ? connected.Average(s => s.PacketLossPercent) : 0.0;
            ConnectionSummary = connected.Count > 0
                ? $"Connected · {connected.Count} Active Controller{(connected.Count > 1 ? "s" : "")}"
                : "Listening on LAN · 0 Connected";

            if (snapshot.SlotIndex == SelectedMonitorSlotIndex)
            {
                OnPropertyChanged(nameof(SelectedMonitorSlot));
                var st = snapshot.CurrentState;
                double sx = EditingRightStick ? st.RightStickX / 32767.0 : st.LeftStickX / 32767.0;
                double sy = EditingRightStick ? st.RightStickY / 32767.0 : st.LeftStickY / 32767.0;
                LiveStickMagnitude = Math.Min(1.0, Math.Sqrt(sx * sx + sy * sy));
            }
        });
    }

    private void OpenWebsite(string url)
    {
        if (!DesktopSystemService.TryOpenExternalUrl(url, out string error))
        {
            StatusBannerText = error;
            _log.Warn("Browser", error);
        }
    }

    private void RunDriverCheck()
    {
        DriverAvailability = _engine.RefreshProviderAvailability();
        _log.Info("VirtualGamepad", $"Driver check: {DriverAvailability.Status} — {DriverAvailability.DiagnosticMessage}");
    }

    private void RunFullDiagnostics()
    {
        RunDriverCheck();
        RefreshNetworkInfo();
        _log.Info("Diagnostics", $"Firewall: {FirewallStatusText}");
        StatusBannerText = "Diagnostics probe completed.";
    }

    private void RefreshNetworkInfo()
    {
        var ips = NexusNetworkHost.GetLocalIpv4Addresses();
        NetworkAdapters.Clear();
        foreach (string ip in ips) NetworkAdapters.Add(ip);
        HostAddressesDisplay = ips.Count > 0 ? string.Join("  |  ", ips) : "127.0.0.1 (No LAN IPv4 detected)";
        FirewallStatusText = DesktopSystemService.CheckFirewallStatusSummary();
        if (IsQrPanelVisible)
        {
            GenerateOrRefreshQrCode();
        }
    }

    private void GenerateOrRefreshQrCode()
    {
        var ips = NexusNetworkHost.GetLocalIpv4Addresses().ToList();
        if (ips.Count == 0) ips.Add("127.0.0.1");
        int tcpPort = _networkHost.IsRunning ? _networkHost.PairingTcpPort : NexusProtocolV1.DefaultPairingTcpPort;
        int udpPort = _networkHost.IsRunning ? _networkHost.InputUdpPort : NexusProtocolV1.DefaultInputUdpPort;

        var issued = _networkHost.QrTokenManager.IssueNew(
            _networkHost.HostId,
            Environment.MachineName,
            ips,
            tcpPort,
            udpPort,
            DesktopSystemService.ProductName);

        _qrPayloadJson = issued.JsonPayload;
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(_qrPayloadJson, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(data);
        byte[] pngBytes = qrCode.GetGraphic(10);

        using var ms = new MemoryStream(pngBytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();

        QrCodeImage = bmp;
        IsQrExpired = false;
        RefreshQrCountdown();
        _log.Info("Security", $"Generated temporary pairing QR code (host IP {issued.Payload.PreferredIp}, valid {QrPairingTokenManager.DefaultTokenLifetime.TotalSeconds:F0}s).");
    }

    private void RefreshQrCountdown()
    {
        int rem = _networkHost.QrTokenManager.RemainingSeconds;
        if (rem <= 0)
        {
            IsQrExpired = true;
            QrStatusText = "QR token expired — click 'Regenerate QR' for a fresh code.";
        }
        else
        {
            IsQrExpired = false;
            var ts = TimeSpan.FromSeconds(rem);
            QrStatusText = $"Temporary token expires in {ts:mm\\:ss} (scan via Camera or Upload QR Image)";
        }
    }

    private void SaveQrCodePngToFile()
    {
        if (string.IsNullOrWhiteSpace(_qrPayloadJson)) GenerateOrRefreshQrCode();
        var dlg = new SaveFileDialog
        {
            FileName = "Controller-Pairing-QR.png",
            Filter = "PNG Image (*.png)|*.png"
        };
        if (dlg.ShowDialog() == true)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(_qrPayloadJson, QRCodeGenerator.ECCLevel.M);
            using var qrCode = new PngByteQRCode(data);
            File.WriteAllBytes(dlg.FileName, qrCode.GetGraphic(12));
            StatusBannerText = $"Saved QR image to {dlg.FileName}.";
        }
    }

    private void RefreshTrustedDevices()
    {
        TrustedDevices.Clear();
        foreach (var d in _trustedStore.GetAll()) TrustedDevices.Add(d);
    }

    private void RefreshProfiles()
    {
        Profiles.Clear();
        foreach (var p in _profileStore.GetAll()) Profiles.Add(p);
    }

    private void LoadStickConfigIntoEditor()
    {
        if (_activeProfile is null) return;
        EditingStickConfig = EditingRightStick ? _activeProfile.RightStick : _activeProfile.LeftStick;
    }

    private void UpdateStickConfig(StickSensitivityConfig updated)
    {
        EditingStickConfig = updated;
    }

    private void SaveCurrentSettings()
    {
        _settingsStore.Save(new AppSettings
        {
            ActiveProfileId = ActiveProfile.Id,
            ThemeName = SelectedThemeName,
            CustomAccentHex = CustomAccentHex,
            WatchdogTimeoutMs = WatchdogTimeoutMs,
            AutoReconnectEnabled = AutoReconnectEnabled,
            PcRumbleForwarding = PcRumbleForwarding,
            StartWithWindows = StartWithWindows,
            HasCompletedOnboarding = _hasCompletedOnboarding,
            VideoTutorialUrl = VideoTutorialUrl
        });
    }

    public async ValueTask DisposeAsync()
    {
        _qrCountdownTimer.Stop();
        _networkHost.QrTokenManager.Invalidate();
        await _networkHost.DisposeAsync();
        _engine.Dispose();
        _gamepadProvider.Dispose();
    }
}
