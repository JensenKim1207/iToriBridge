using System.ComponentModel;
using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IToriBridge.Core;
using Forms = System.Windows.Forms;

namespace IToriBridge;

public partial class MainWindow : Window
{
    private readonly RelayEngine _relay = new();
    private readonly HeartbeatService _heartbeat;
    private readonly BridgeSyncService _sync;
    private static readonly string BridgeId = BridgePayload.StableBridgeId();
    private static readonly string MachineHash = BridgePayload.MachineHashValue();
    private Forms.NotifyIcon? _tray;
    private bool _exiting;
    private RelayEvent? _last;
    private readonly SubPhoneLocator _locator = new(() => App.Settings);
    private AdapterAddress? _bind;
    private readonly System.Windows.Threading.DispatcherTimer _netTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    // ---- v2.0 ----
    private readonly TapSessionManager _tap = new();
    private readonly Itb3Server _itb3;
    private readonly TokenValidator _tokens;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private PhoneTile? _singleTile;
    private readonly Dictionary<string, PhoneTile> _gridTiles = new(StringComparer.Ordinal);
    private sealed class UiVideoSlot { public int Pending; public WriteableBitmap? Bitmap; }
    private readonly Dictionary<string, ImageSource> _frames = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, UiVideoSlot> _videoSlots = new(StringComparer.Ordinal);
    private string? _selected;
    private bool _grid;
    private bool _screenOn = true;
    private bool _wide;
    private int _maxDevices = 1;
    private string _plan = "trial";
    private int? _allowedHere;

    // ---- v2.1.2: Pop-out individual phone windows ----
    private readonly PopoutTracker _popoutTracker = new();
    private readonly Dictionary<string, PopoutWindow> _popouts = new(StringComparer.Ordinal);

    // ---- v2.1: Multi-Sync Control & Remote PC Viewer Mode ----
    private readonly MultiSyncController _syncCtrl = new();
    private readonly MultiSyncDispatcher _syncDispatch = new();
    private readonly KeyboardDispatchQueue _keyDispatch = new();
    private BatteryMonitor? _battery;
    private readonly RemoteBridgeClient _remote = new();
    private List<RemoteBridgeInfo> _remoteBridges = new();
    private bool _remoteMode;

    /// <summary>Telemetry view of the phones: link up (Streaming/Preview) and whether a frame has arrived. Runs off the UI thread.</summary>
    private List<(bool Connected, bool HasFrame)> TelemetryPhones()
    {
        var list = _remoteMode ? _remote.Snapshot() : _tap.Snapshot();
        var o = new List<(bool, bool)>(list.Count);
        foreach (var p in list)
        {
            bool up = p.IsConnected || p.State is PhoneState.Streaming or PhoneState.Preview;
            o.Add((up, up && p.LastFrameAt != null));
        }
        return o;
    }
    private bool _remoteAutoTried;
    private readonly System.Windows.Threading.DispatcherTimer _remoteTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool IsControlActive => _remoteMode ? _remote.Connected : _relay.Running;

    private AppSettings S => App.Settings;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var c in Loc.Choices) LanguageBox.Items.Add(c.Name);
        LanguageBox.SelectedIndex = Array.FindIndex(Loc.Choices, c => c.Lang == Loc.I.Language);
        _heartbeat = new HeartbeatService(App.Api, () => App.Session?.Token);
        // Silent usage info for the admin page: read phone snapshots on the heartbeat thread (both snapshots are lock-protected).
        App.Api.TelemetrySource = () => HeartbeatTelemetry.Safe(TelemetryPhones);
        _heartbeat.Blocked += () => Dispatcher.BeginInvoke(OnBlocked);
        _heartbeat.SignedOut += () => Dispatcher.BeginInvoke(() => OnSignOut(this, new RoutedEventArgs()));
        _sync = new BridgeSyncService(App.Api, () => App.Session?.Token, () => Dispatcher.Invoke(SyncSnapshot));
        _sync.Blocked += () => Dispatcher.BeginInvoke(OnBlocked);
        _sync.SignedOut += () => Dispatcher.BeginInvoke(() => OnSignOut(this, new RoutedEventArgs()));
        _sync.TrialRejected += () => Dispatcher.BeginInvoke(OnTrialRejected);
        _sync.AccountInfo += (max, plan, allowed) => Dispatcher.BeginInvoke(() => SetQuota(max, plan, allowed));
        _relay.Event += e => Dispatcher.BeginInvoke(() => { _last = e; Refresh(); });
        _locator.Changed += () => Dispatcher.BeginInvoke(OnLocatorChanged);

        _tokens = new TokenValidator(App.Api, () => App.Session?.Token);
        _itb3 = new Itb3Server(_tap, _tokens);
        _relay.Itb3Handler = _itb3.HandleAsync;
        _tap.Changed += () => Dispatcher.BeginInvoke(Refresh);
        _tap.PreviewFrame += OnPreviewFrame;
        _tap.PreviewVideoReady += OnPreviewVideoReady;
        _remote.Changed += () => Dispatcher.BeginInvoke(Refresh);
        _remote.PreviewFrame += OnPreviewFrame;
        _remote.PreviewVideoReady += OnPreviewVideoReady;
        IsVisibleChanged += (_, _) => Refresh();
        PreviewKeyDown += OnWindowPreviewKeyDown;
        _battery = new BatteryMonitor(() => _phones.Select(p => new BatteryPhoneHint(p.Id, p.Name, p.Model, p.Address)).ToList());
        _battery.Updated += () => Dispatcher.BeginInvoke(() => { _listSig = ""; Refresh(); RefreshPopoutBatteryTitles(); });
        _battery.Start();
        Closed += (_, _) => _battery?.Dispose();
        PreviewKeyUp += OnWindowPreviewKeyUp;
        Deactivated += (_, _) => ReleaseAllHeldKeys();
        Closed += (_, _) => ReleaseAllHeldKeys();
        if (!string.IsNullOrWhiteSpace(S.PairingModel)) _tap.Model = S.PairingModel!;
        _tap.PreviewIntervalMs = Math.Clamp(S.PreviewIntervalMs, 300, 5000);
        _screenOn = S.PreviewOn;
        _grid = S.GridView;
        _selected = S.SelectedPhone;
        _maxDevices = Math.Clamp(App.MaxDevices, 1, 10);
        _plan = App.Plan;
        _tap.MaxDevices = _maxDevices;
        _tap.LoadPhonePreferences(S.PhonePrefs);

        _bind = NetworkInfo.AutoBind();
        LoadSettingsFields();
        CreateTray();
        _locator.Start();
        _netTimer.Tick += (_, _) => { if (!_relay.Running) _bind = NetworkInfo.AutoBind(); Refresh(); };
        _netTimer.Start();
        _remoteTimer.Tick += (_, _) => { _ = DiscoverRemoteBridgesAsync(allowAutoConnect: false); };
        _remoteTimer.Start();
        SizeChanged += (_, _) => ApplyLayout();
        Loc.I.LanguageChanged += OnLanguageChanged;
        ContentRendered += (_, _) =>
        {
            _ = StartupAsync();
            // Store (MSIX) build: the Microsoft Store handles updates; never check GitHub Releases.
            if (AutoUpdater.SelfUpdateEnabled) _ = CheckForUpdatesBackgroundAsync();
            if (StoreBuild.IsStore) _ = InitStoreStartupAsync();
        };
        Refresh();
    }

    // ---------- Layout ----------
    private void OnNav(object sender, RoutedEventArgs e)
    {
        if (ConnectPage == null) return;
        bool connect = NavConnect.IsChecked == true || NavView.IsChecked == true;
        if (!connect) ReleaseAllHeldKeys();
        ConnectPage.Visibility = connect ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GuidePage.Visibility = NavGuide.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        bool wide = NavView.IsChecked == true;
        _wide = wide;
        ApplyLayout();
        Refresh();
    }

    /// <summary>Compact width of the center 「연결」 panel, so the live screens get most of the window.</summary>
    private const double ConnectPanelWidth = 312;

    /// <summary>"화면 보기" gives the live view the whole page.</summary>
    private void ApplyLayout()
    {
        if (ConnectPage == null) return;
        LeftPanel.Visibility = _wide ? Visibility.Collapsed : Visibility.Visible;
        LeftColumn.Width = _wide ? new GridLength(0) : new GridLength(ConnectPanelWidth);
        GapColumn.Width = new GridLength(_wide ? 0 : 8);
        // The tall page title only sits above the settings/guide pages' look; on the connect/view page a slim title
        // row leaves more height for the phone screens.
        bool slim = ConnectPage.Visibility == Visibility.Visible;
        TitleRow.Height = new GridLength(slim ? 40 : 56);
        PageTitle.FontSize = slim ? 22 : 28;
        HwButtons.Columns = 3;
        ArrangeGrid();
    }

    // ---------- State to UI ----------
    private string AddressValue => (_bind?.Address.ToString() ?? "-") + ":" + S.Port;

    private void OnLocatorChanged()
    {
        if (_locator.LearnedId != null && (_locator.LearnedId != S.SubPhoneId || _locator.LearnedPort != S.LastSubPort))
        {
            S.SubPhoneId = _locator.LearnedId;
            S.LastSubPort = _locator.LearnedPort;
            try { S.Save(); } catch { }
        }
        if (_relay.Running) _sync.Kick();
        Refresh();
    }

    /// <summary>What the account should know about this PC right now (null while the bridge is stopped).</summary>
    private BridgePayload? SyncSnapshot()
    {
        var ep = _relay.ListenEndPoint;
        if (ep == null) return null;
        var st = _locator.State;
        string mode = st.Mode switch { SubPhoneMode.Usb => "usb", SubPhoneMode.WiFi => "wifi", SubPhoneMode.Manual => "manual", _ => "searching" };
        int? subPort = st.Mode == SubPhoneMode.Usb && st.Route == UsbRoute.Usbmux ? st.UsbmuxPort
            : st.Endpoint?.Port ?? (_locator.LearnedPort > 0 ? _locator.LearnedPort : null);
        var devices = new List<BridgeDevice>();
        try
        {
            foreach (var p in _tap.Snapshot().Where(x => x.Allowed))
            {
                bool live = p.State is PhoneState.Streaming or PhoneState.Preview;
                string dm = live ? (p.Address.StartsWith("USB") ? "usb" : "wifi") : "offline";
                devices.Add(new BridgeDevice(p.Id, p.Name, p.Model, p.OsVersion ?? "", live, dm, p.Address));
            }
        }
        catch { }
        return new BridgePayload(BridgeId, Environment.MachineName, ep.Address.ToString(), ep.Port, mode, st.PathText,
            _locator.LearnedId, _locator.LearnedAuthTags, subPort, st.Reachable, BridgeDefaults.AppVersion, MachineHash, devices);
    }

    private List<PhoneInfo> _phones = new();
    private string _listSig = "";

    private void Refresh()
    {
        if (StatusText == null) return;
        bool on = _relay.Running;
        var good = (Brush)FindResource("Good");
        var off = new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x8A));
        if (_remoteMode)
        {
            StatusDot.Fill = _remote.Connected ? good : off;
            StatusText.Text = Loc.T("RemoteControlMode");
            var rb = _remote.ActiveBridge;
            StatusSub.Text = rb != null ? Loc.F("RemoteConnectedTo", rb.PcName, rb.Host, rb.Port) : Loc.T("RemoteWaiting");
            StartStopButton.Content = Loc.T("StartThisPc");
            StartStopButton.Style = (Style)FindResource(typeof(Button));
        }
        else
        {
            StatusDot.Fill = on ? good : off;
            StatusText.Text = Loc.T(on ? "BridgeRunning" : "BridgeStopped");
            StatusSub.Text = Loc.F("StatusLine", S.Port, _bind != null ? _bind.KindLabel + " (" + _bind.Address + ")" : Loc.T("NoNetwork"))
                + (on && _itb3.Clients > 0 ? Loc.F("StatusClients", _itb3.Clients) : "");
            StartStopButton.Content = Loc.T(on ? "Stop" : "Start");
            StartStopButton.Style = on ? (Style)FindResource(typeof(Button)) : (Style)FindResource("AccentButton");
        }
        AddressText.Text = AddressValue;
        PageTitle.Text = Loc.T(NavSettings.IsChecked == true ? "NavSettings" : NavGuide.IsChecked == true ? "NavGuide" : NavView.IsChecked == true ? "NavView" : "NavConnect");
        AccountText.Text = App.Session?.Email ?? "-";

        try { _phones = _remoteMode ? _remote.Snapshot() : _tap.Snapshot(); } catch { _phones = new(); }
        _syncCtrl.Prune(_phones.Where(p => p.Allowed).Select(p => p.Id));
        UpdateAccountBadge();
        UpdateRemoteBanner();
        UpdatePhoneList();
        UpdateViews();
        UpdateEngineText();

        LastConnText.Text = (_remoteMode ? Loc.T("RemoteTagPrefix") : "") + Loc.F("FooterConnected", _phones.Count(p => p.State is PhoneState.Streaming or PhoneState.Preview))
            + (_remoteMode ? "" : Loc.F("FooterPort", S.Port))
            + (_last == null ? "" : Loc.F("FooterLastConn", _last.At.ToString("HH:mm"), Loc.T(_last.Kind switch { RelayEventKind.Connected => "RelayConnected", RelayEventKind.Closed => "RelayClosed", _ => "RelayFailed" })));
        if (VersionText != null) VersionText.Text = Loc.F("CurrentVersionLabel", BridgeDefaults.AppVersion);
        if (_tray != null)
        {
            _tray.Text = "iToriBridge v2.1.4 · " + Loc.T(_remoteMode ? "RemoteControlling" : on ? "Running" : "Stopped");
            _tray.ContextMenuStrip!.Items[0].Text = Loc.T("TrayOpen");
            _tray.ContextMenuStrip!.Items[1].Text = Loc.T(on ? "Stop" : "Start");
            _tray.ContextMenuStrip!.Items[2].Text = Loc.T("Exit");
        }
    }

    private void UpdateAccountBadge()
    {
        bool trial = _plan == "trial" || _maxDevices <= 1;
        AccountBadgeText.Text = trial ? Loc.T("AccountTrialBadge") : Loc.F("AccountMaxBadge", _maxDevices);
        int used = _phones.Count(p => p.Allowed);
        AccountUsage.Text = Loc.F("AccountUsage", used, _maxDevices) + (_allowedHere is int a && a != _maxDevices ? Loc.F("AccountUsageThisPc", a) : "");
    }

    private void SetQuota(int max, string? plan, int? allowed)
    {
        if (max > 0) { _maxDevices = Math.Clamp(max, 1, 10); App.MaxDevices = _maxDevices; }
        if (!string.IsNullOrEmpty(plan)) { _plan = plan!; App.Plan = _plan; }
        _allowedHere = allowed;
        // Phones allowed on this PC = account quota minus phones used by other online PCs of the account.
        _tap.MaxDevices = Math.Clamp(_allowedHere is int a ? Math.Min(a, _maxDevices) : _maxDevices, 1, 10);
        _remote.MaxDevices = _maxDevices;
        Refresh();
    }

    private async Task LoadAccountAsync()
    {
        var tok = App.Session?.Token;
        if (tok == null) return;
        try
        {
            var me = await App.Api.MeAsync(tok);
            if (me.Error == ApiError.Blocked) { OnBlocked(); return; }
            if (me.Ok) { if (me.UserId != null) App.UserId = me.UserId; SetQuota(me.MaxDevices, me.Plan, null); }
        }
        catch { }
    }

    private static Brush Rgb(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

    private (string Text, Brush Color) StateLabel(PhoneInfo p) => p.State switch
    {
        PhoneState.Streaming => (Loc.T("StateStreaming"), (Brush)FindResource("Good")),
        PhoneState.Preview => (Loc.T("StatePreview"), (Brush)FindResource("Good")),
        PhoneState.OverLimit => (Loc.T("StateOverLimit"), (Brush)FindResource("Bad")),
        PhoneState.Failed => (Loc.T("StateFailed"), Rgb(0xC4, 0x8A, 0x00)),
        PhoneState.Connecting => (Loc.T("StateConnecting"), Rgb(0xC4, 0x8A, 0x00)),
        PhoneState.Offline when !_relay.Running => (Loc.T("StateWaiting"), Rgb(0x8A, 0x8A, 0x8A)),
        _ => (Loc.T("StateSearching"), Rgb(0xC4, 0x8A, 0x00)),
    };

    private void UpdatePhoneList()
    {
        int shown = Math.Min(_phones.Count, 10);
        PhonesSummary.Text = _phones.Count == 0 ? "" : Loc.F("PhonesSummary", _phones.Count(p => p.State is PhoneState.Streaming or PhoneState.Preview), _phones.Count);
        var sig = string.Join("|", _phones.Take(10).Select(p => p.Id + ";" + p.Name + ";" + p.Model + ";" + p.Address + ";" + p.State + ";" + p.Detail + ";" + p.IsUsb + ";" + p.IsConnected + ";" + p.TransportPref + ";" + p.PerfMode + ";" + _selected))
            + "#" + _maxDevices + "#" + _relay.Running + "#" + _remoteMode + "#" + Loc.I.Language + "#" + BatterySignature();
        if (sig == _listSig) return;
        _listSig = sig;
        PhoneList.Children.Clear();
        if (shown == 0)
        {
            PhoneList.Children.Add(new TextBlock
            {
                Text = Loc.T("NoPairedPhones"),
                TextAlignment = TextAlignment.Center, Foreground = (Brush)FindResource("InkSecondary"), Margin = new Thickness(0, 40, 0, 0),
            });
            return;
        }
        for (int i = 0; i < shown; i++) PhoneList.Children.Add(BuildRow(_phones[i]));
    }

    private UIElement BuildRow(PhoneInfo p)
    {
        bool sel = p.Id == _selected;
        var row = new Border
        {
            Background = (Brush)FindResource("Surface"),
            BorderBrush = sel ? (Brush)FindResource("Accent") : (Brush)FindResource("Stroke"),
            BorderThickness = new Thickness(sel ? 1.5 : 1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 0, 5),
            Cursor = System.Windows.Input.Cursors.Hand, Tag = p.Id,
        };
        row.MouseLeftButtonUp += (_, _) => SelectPhone(p.Id);

        var outer = new StackPanel();
        var dock = new DockPanel();
        dock.Children.Add(new TextBlock { Text = p.Index + ".", Width = 16, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("InkSecondary") });
        dock.Children.Add(new Border { Width = 18, Height = 28, CornerRadius = new CornerRadius(4), Background = Rgb(0x2C, 0x2C, 0x2E), Margin = new Thickness(1, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        var btn = new Button { Content = Loc.T(sel ? "Viewing" : "ViewScreen"), Padding = new Thickness(7, 3, 7, 3), MinWidth = 0, FontSize = 12, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = p.Allowed };
        if (sel) btn.Style = (Style)FindResource("AccentButton");
        btn.Click += (_, _) => { SelectPhone(p.Id); if (_grid) SetGrid(false); };
        DockPanel.SetDock(btn, Dock.Right);
        dock.Children.Add(btn);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var nameRow = new DockPanel();
        if (p.IsConnected)
        {
            var badge = new Border
            {
                Background = p.IsUsb ? Rgb(0x02, 0x84, 0xC7) : Rgb(0x15, 0x80, 0x3D),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            badge.Child = new TextBlock
            {
                Text = Loc.T(p.IsUsb ? "BadgeUsb" : "BadgeWifi"),
                Foreground = Brushes.White,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(badge, Dock.Right);
            nameRow.Children.Add(badge);
        }
        var bat = BatteryBadge(p.Id);
        if (bat != null)
        {
            DockPanel.SetDock(bat, Dock.Right);
            nameRow.Children.Add(bat);
        }
        nameRow.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        text.Children.Add(nameRow);
        string sub = (p.Model.Length > 0 ? p.Model : "iPhone") + (p.Address.Length > 0 ? " · " + p.Address : "");
        text.Children.Add(new TextBlock { Text = sub, Style = (Style)FindResource("Secondary"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
        var (label, color) = StateLabel(p);
        var st = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        st.Children.Add(new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = color, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
        var stText = new TextBlock { Text = label, FontSize = 11, Foreground = color, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = p.Detail };
        st.Children.Add(stText);
        text.Children.Add(st);
        dock.Children.Add(text);
        outer.Children.Add(dock);

        // v2.1.2: Compact per-phone Transport & Performance Mode dropdowns (supports batch-apply when 2+ phones checked)
        if (!_remoteMode && p.Allowed)
        {
            var optGrid = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            optGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var transportBox = new ComboBox
            {
                FontSize = 11,
                Height = 24,
                Padding = new Thickness(5, 1, 5, 1),
                ToolTip = Loc.T("TransportTip"),
            };
            transportBox.Items.Add(Loc.T("TransportAuto"));
            transportBox.Items.Add(Loc.T("TransportUsbOnly"));
            transportBox.Items.Add(Loc.T("TransportWifiOnly"));
            transportBox.SelectedIndex = (int)p.TransportPref;
            transportBox.MouseLeftButtonUp += (_, e) => e.Handled = true;
            transportBox.SelectionChanged += (_, _) =>
            {
                if (transportBox.SelectedIndex < 0) return;
                ApplyPhoneTransportPreference(p.Id, (PhoneTransportPref)transportBox.SelectedIndex);
            };
            Grid.SetColumn(transportBox, 0);
            optGrid.Children.Add(transportBox);

            var modeBox = new ComboBox
            {
                FontSize = 11,
                Height = 24,
                Padding = new Thickness(5, 1, 5, 1),
                ToolTip = Loc.T("ModeTip"),
            };
            modeBox.Items.Add(Loc.T("ModePerformance"));
            modeBox.Items.Add(Loc.T("ModeSpeed"));
            modeBox.Items.Add(Loc.T("ModeStability"));
            modeBox.SelectedIndex = (int)p.PerfMode;
            modeBox.MouseLeftButtonUp += (_, e) => e.Handled = true;
            modeBox.SelectionChanged += (_, _) =>
            {
                if (modeBox.SelectedIndex < 0) return;
                ApplyPhonePerfModePreference(p.Id, (PhonePerfMode)modeBox.SelectedIndex);
            };
            Grid.SetColumn(modeBox, 2);
            optGrid.Children.Add(modeBox);

            outer.Children.Add(optGrid);
        }

        row.Child = outer;

        var menu = new ContextMenu();
        var popoutItem = new MenuItem { Header = Loc.T("PopoutMenu") };
        popoutItem.Click += (_, _) => OpenPopout(p.Id);
        var rename = new MenuItem { Header = Loc.T("RenameMenu") };
        rename.Click += (_, _) => RenamePhone(p);
        var unpair = new MenuItem { Header = Loc.T("UnpairMenu") };
        unpair.Click += (_, _) =>
        {
            if (MessageBox.Show(this, Loc.F("UnpairConfirm", p.Name), "iToriBridge", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            ClosePopout(p.Id);
            _tap.Unpair(p.Id);
            _frames.Remove(p.Id);
            _videoSlots.TryRemove(p.Id, out _);
            if (_selected == p.Id) _selected = null;
            _sync.Kick();
            Refresh();
        };
        var reconnect = new MenuItem { Header = Loc.T("ReconnectMenu") };
        reconnect.Click += (_, _) => ReconnectPhone(p.Id);
        menu.Items.Add(popoutItem);
        menu.Items.Add(reconnect);
        menu.Items.Add(rename);
        menu.Items.Add(unpair);
        row.ContextMenu = menu;
        return row;
    }

    private void ApplyPhoneTransportPreference(string sourceId, PhoneTransportPref pref)
    {
        var allowedIds = _phones.Where(x => x.Allowed).Select(x => x.Id).ToList();
        var targets = _syncCtrl.ResolveBatchTargets(sourceId, allowedIds);
        foreach (var id in targets)
        {
            S.SetPhonePrefs(id, transport: pref);
            _tap.SetPhoneTransportPref(id, pref);
        }
        try { S.Save(); } catch { }
        Refresh();
    }

    private void ApplyPhonePerfModePreference(string sourceId, PhonePerfMode mode)
    {
        var allowedIds = _phones.Where(x => x.Allowed).Select(x => x.Id).ToList();
        var targets = _syncCtrl.ResolveBatchTargets(sourceId, allowedIds);
        foreach (var id in targets)
        {
            S.SetPhonePrefs(id, mode: mode);
            _tap.SetPhonePerfMode(id, mode);
        }
        try { S.Save(); } catch { }
        Refresh();
    }

    private void RenamePhone(PhoneInfo p)
    {
        var w = new Window { Title = Loc.T("RenameTitle"), Width = 340, Height = 160, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, Background = (Brush)FindResource("Mica") };
        var sp = new StackPanel { Margin = new Thickness(16) };
        var box = new TextBox { Text = p.Name, MaxLength = 40 };
        var ok = new Button { Content = Loc.T("Save"), Style = (Style)FindResource("AccentButton"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), IsDefault = true };
        ok.Click += (_, _) => { _tap.Rename(p.Id, box.Text); _sync.Kick(); w.DialogResult = true; };
        sp.Children.Add(new TextBlock { Text = Loc.T("RenamePrompt"), Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(box); sp.Children.Add(ok);
        w.Content = sp;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        w.ShowDialog();
        Refresh();
    }

    private void SelectPhone(string id)
    {
        _selected = id;
        S.SelectedPhone = id;
        try { S.Save(); } catch { }
        Refresh();
    }

    // ---------- Live views ----------
    private PhoneInfo? SelectedInfo()
    {
        var list = _phones.Where(p => p.Allowed).ToList();
        if (list.Count == 0) return null;
        return list.FirstOrDefault(p => p.Id == _selected) ?? list[0];
    }

    private void EnsureTiles()
    {
        if (_singleTile == null)
        {
            _singleTile = new PhoneTile("", compact: false);
            _singleTile.SetPopoutButtonVisible(true);
            WireTile(_singleTile);
            SingleHost.Child = _singleTile;
        }
    }

    /// <summary>
    /// Keyboard → selected phone, handled once for the whole window from physical keys (WPF Key), so Shift (ㅆ ㄲ …),
    /// Ctrl+Space / 한/영 and Ctrl+A/C/X/V/Z work no matter which element has focus (focus is lost after minimizing /
    /// tray restore or clicking a button) and regardless of the Windows Korean IME state. Handling the key here stops
    /// WPF from raising TextInput for it, so a letter is never typed twice. WPF text boxes keep their own keys.
    /// </summary>
    private IReadOnlyList<string> ResolveActionTargets(string sourceId)
    {
        var allowedIds = _phones.Where(p => p.Allowed).Select(p => p.Id).ToList();
        return _syncCtrl.ResolveTargets(sourceId, allowedIds);
    }

    private bool SendTouchDirect(string id, int phase, int x, int y) => _remoteMode ? _remote.SendTouch(id, phase, x, y) : _tap.SendTouch(id, phase, x, y);
    private bool SendKeyUsageDirect(string id, ushort usage, byte mods) => SendKeyPhaseDirect(id, 4, usage, mods);
    private bool SendKeyPhaseDirect(string id, uint phase, ushort usage, byte mods) => _remoteMode ? _remote.SendKeyPhase(id, phase, usage, mods) : _tap.SendKeyPhase(id, phase, usage, mods);
    private readonly HeldKeyTracker _heldKeys = new();
    private void SendKeyboardDirect(string id, string text) { if (_remoteMode) _remote.SendKeyboard(id, text); else _tap.SendKeyboard(id, text); }
    private bool SendHardwareButtonDirect(string id, string button) => _remoteMode ? _remote.SendHardwareButton(id, button) : _tap.SendHardwareButton(id, button);
    private void SendWheelDirect(string id, int delta, int rot) { if (_remoteMode) _remote.SendWheel(id, delta, rot); else _tap.SendWheel(id, delta, rot); }

    private int RotationOfDevice(string id)
    {
        if (_grid && _gridTiles.TryGetValue(id, out var gt)) return gt.RotationDegrees;
        if (!_grid && _singleTile != null && _singleTile.DeviceId == id) return _singleTile.RotationDegrees;
        return ManualRotationOf(id);
    }

    private void OnWindowPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Handled) return;
        var focused = System.Windows.Input.Keyboard.FocusedElement;
        if (focused is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.PasswordBox or System.Windows.Controls.ComboBox) return;
        if (ConnectPage.Visibility != Visibility.Visible || !IsControlActive) return;
        var key = e.Key == System.Windows.Input.Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (key == System.Windows.Input.Key.System) key = e.SystemKey;
        var m = System.Windows.Input.Keyboard.Modifiers;
        if (!Core.PhoneKeyMap.MapPhysical((int)key, (m & System.Windows.Input.ModifierKeys.Control) != 0,
                (m & System.Windows.Input.ModifierKeys.Shift) != 0, (m & System.Windows.Input.ModifierKeys.Alt) != 0, out var usage, out var mods)) return;
        var sel = SelectedInfo();
        if (sel == null || !sel.Allowed) return;
        HandlePhysicalKeyDown(sel.Id, usage, mods, e.IsRepeat);
        e.Handled = true;
    }

    private void OnWindowPreviewKeyUp(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var key = e.Key == System.Windows.Input.Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (key == System.Windows.Input.Key.System) key = e.SystemKey;
        ushort usage = Core.PhoneKeyMap.UsageOf((int)key);
        if (Core.PhoneKeyMap.IsLanguageKey((int)key)) usage = Core.PhoneKeyMap.HidSpace;
        if (usage == 0) return;
        if (ReleaseHeldKey(usage)) e.Handled = true;
    }

    /// <summary>Pop-out windows send keys to the phone shown in that window, not to the board selection.</summary>
    private void ForwardPhysicalKey(string deviceId, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Handled) return;
        var focused = System.Windows.Input.Keyboard.FocusedElement;
        if (focused is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.PasswordBox or System.Windows.Controls.ComboBox) return;
        if (!IsControlActive || deviceId.Length == 0) return;
        var key = e.Key == System.Windows.Input.Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        if (key == System.Windows.Input.Key.System) key = e.SystemKey;
        var m = System.Windows.Input.Keyboard.Modifiers;
        if (!Core.PhoneKeyMap.MapPhysical((int)key, (m & System.Windows.Input.ModifierKeys.Control) != 0,
                (m & System.Windows.Input.ModifierKeys.Shift) != 0, (m & System.Windows.Input.ModifierKeys.Alt) != 0, out var usage, out var mods)) return;
        HandlePhysicalKeyDown(deviceId, usage, mods, e.IsRepeat);
        e.Handled = true;
    }

    private void HandlePhysicalKeyDown(string sourceId, ushort usage, byte mods, bool isRepeat)
    {
        bool tapOnly = (usage == Core.PhoneKeyMap.HidSpace && mods == Core.PhoneKeyMap.LeftCtrl) || (mods & Core.PhoneKeyMap.LeftGui) != 0;
        if (tapOnly)
        {
            if (!isRepeat) DispatchKeyUsage(sourceId, usage, mods, false);
            return;
        }
        if (isRepeat || _heldKeys.IsHeld(usage)) return;
        var targets = ResolveActionTargets(sourceId);
        if (targets.Count == 0) targets = new[] { sourceId };
        var accepted = _heldKeys.Press(usage, mods, targets);
        if (accepted == null) return;
        foreach (var id in accepted)
            _keyDispatch.PostOrdered(id, () => SendKeyPhaseDirect(id, 1, usage, mods));
    }

    private bool ReleaseHeldKey(ushort usage)
    {
        var held = _heldKeys.Release(usage);
        if (held == null) return false;
        var (mods, targets) = held.Value;
        foreach (var id in targets)
            _keyDispatch.PostOrdered(id, () => SendKeyPhaseDirect(id, 2, usage, mods));
        return true;
    }

    internal void ReleaseAllHeldKeys()
    {
        var all = _heldKeys.ReleaseAll();
        var phones = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in all)
        {
            foreach (var id in item.Targets)
            {
                phones.Add(id);
                var usage = item.Usage;
                var mods = item.Mods;
                _keyDispatch.PostOrdered(id, () => SendKeyPhaseDirect(id, 2, usage, mods));
            }
        }
        foreach (var id in phones)
            _keyDispatch.PostOrdered(id, () => SendKeyPhaseDirect(id, 3, 0, 0));
    }


    /// <summary>Queues keyboard taps off the UI thread. Used by the main window and by pop-out windows.</summary>
    internal void DispatchKeyUsage(string sourceId, ushort usage, byte mods, bool isRepeat)
    {
        var targets = ResolveActionTargets(sourceId);
        if (targets.Count == 0) targets = new[] { sourceId };
        foreach (var id in targets)
            _keyDispatch.Post(id, usage, mods, isRepeat, (target, u, m) => SendKeyUsageDirect(target, u, m));
    }

    internal void DispatchKeyboardText(string sourceId, string text)
    {
        var targets = ResolveActionTargets(sourceId);
        foreach (var id in targets)
            _keyDispatch.Post(id, 0xFFFF, 0, false, (target, _, _) => SendKeyboardDirect(target, text));
    }


    private void RefreshPopoutBatteryTitles()
    {
        foreach (var kv in _popouts)
        {
            var info = _phones.FirstOrDefault(p => p.Id == kv.Key);
            string name = info != null ? (info.Index + ". " + info.Name) : kv.Key;
            kv.Value.UpdateTitle(name + BatterySuffix(kv.Key));
        }
    }

    private string BatterySignature()
    {
        if (_battery == null) return "";
        return string.Join(",", _phones.Select(p =>
        {
            var b = _battery.Get(p.Id);
            return b == null ? "" : p.Id + ":" + b.Percent + ":" + b.IsCharging + ":" + b.ExternalConnected;
        }));
    }

    private string BatterySuffix(string id)
    {
        var b = _battery?.Get(id);
        return b == null ? "" : " · " + BatteryMonitor.FormatBadge(b);
    }

    private Border? BatteryBadge(string id)
    {
        var b = _battery?.Get(id);
        if (b == null) return null;
        bool charging = b.IsCharging || b.ExternalConnected;
        var bg = charging ? Rgb(0x15, 0x80, 0x3D) : (b.Percent <= 20 ? Rgb(0xDC, 0x26, 0x26) : Rgb(0x4B, 0x55, 0x63));
        var badge = new Border
        {
            Background = bg,
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(5, 1, 5, 1),
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Loc.F(charging ? "BatteryChargingTip" : "BatteryLevelTip", b.Percent),
        };
        badge.Child = new TextBlock
        {
            Text = BatteryMonitor.FormatBadge(b),
            Foreground = Brushes.White,
            FontSize = 10,
            FontWeight = FontWeights.Bold,
        };
        return badge;
    }

    private void WireTile(PhoneTile t)
    {
        t.Touch += (tile, phase, x, y) =>
        {
            if (tile.DeviceId.Length == 0 || !IsControlActive) return;
            var targets = ResolveActionTargets(tile.DeviceId);
            if (targets.Count == 1) SendTouchDirect(targets[0], phase, x, y);
            else _syncDispatch.Broadcast(targets, id => SendTouchDirect(id, phase, x, y));
        };
        t.Picked += tile => { if (tile.DeviceId.Length > 0 && tile.DeviceId != _selected) SelectPhone(tile.DeviceId); };
        t.Typed += (tile, text) =>
        {
            if (tile.DeviceId.Length == 0 || !IsControlActive) return;
            var targets = ResolveActionTargets(tile.DeviceId);
            DispatchKeyboardText(tile.DeviceId, text);
        };
        t.KeyUsage += (tile, usage, mods) =>
        {
            if (tile.DeviceId.Length == 0 || !IsControlActive) return;
            var targets = ResolveActionTargets(tile.DeviceId);
            DispatchKeyUsage(tile.DeviceId, usage, mods, false);
        };
        t.Wheel += (tile, delta) =>
        {
            if (tile.DeviceId.Length == 0 || !IsControlActive) return;
            var targets = ResolveActionTargets(tile.DeviceId);
            if (targets.Count == 1) SendWheelDirect(targets[0], delta, tile.RotationDegrees);
            else _syncDispatch.Broadcast(targets, id => SendWheelDirect(id, delta, RotationOfDevice(id)));
        };
        t.SyncToggled += (tile, on) =>
        {
            if (tile.DeviceId.Length == 0) return;
            _syncCtrl.SetChecked(tile.DeviceId, on);
            Refresh();
        };
        // v2.1.2 fix: header double-click, the ↗ button, and the placeholder buttons all raise these events.
        // They were never subscribed, so only the phone-card right-click menu opened a pop-out window.
        t.PopoutRequested += tile => { if (!string.IsNullOrEmpty(tile.DeviceId)) OpenPopout(tile.DeviceId); };
        t.ReconnectRequested += tile => { if (!string.IsNullOrEmpty(tile.DeviceId)) ReconnectPhone(tile.DeviceId); };
        t.ScreenContextMenuRequested += tile =>
        {
            if (string.IsNullOrEmpty(tile.DeviceId)) return;
            var menu = BuildPhoneMenu(tile.DeviceId);
            menu.PlacementTarget = tile;
            menu.IsOpen = true;
        };
        t.PopoutFocusRequested += tile => { if (!string.IsNullOrEmpty(tile.DeviceId)) FocusPopout(tile.DeviceId); };
        t.PopoutReturnRequested += tile => { if (!string.IsNullOrEmpty(tile.DeviceId)) ClosePopout(tile.DeviceId); };
    }

    private static void SetDevice(PhoneTile t, string id)
    {
        if (t.DeviceId != id) t.Rebind(id);
    }

    private void UpdateViews()
    {
        EnsureTiles();
        PreviewToggle.IsChecked = _screenOn;
        PreviewToggleText.Text = Loc.T(_screenOn ? "PreviewOn" : "PreviewOff");
        SingleModeButton.Style = _grid ? (Style)FindResource(typeof(Button)) : (Style)FindResource("AccentButton");
        GridModeButton.Style = _grid ? (Style)FindResource("AccentButton") : (Style)FindResource(typeof(Button));
        // Keep decoding while the window is minimized or hidden in the tray, so restoring it shows the live screen at once
        // (pausing here deactivated the HEVC preview; on restore it needed a keyframe, which restarted the stream = 「연결 중」 delay).
        _tap.PreviewEnabled = _screenOn;
        _remote.PreviewEnabled = _screenOn;

        var allowed = _phones.Where(p => p.Allowed).ToList();
        var allowedIds = allowed.Select(p => p.Id).ToList();
        var sel = SelectedInfo();
        if (sel != null) _selected = sel.Id;

        // Multi-Sync toolbar state
        int checkedCount = _syncCtrl.CheckedCount(allowedIds);
        bool syncOn = _syncCtrl.Enabled;
        if (SyncToggleButton != null)
        {
            SyncToggleButton.IsEnabled = allowed.Count > 0;
            SyncToggleButton.Content = syncOn ? Loc.F("SyncControlOn", checkedCount) : Loc.T("SyncControl");
            if (syncOn)
            {
                SyncToggleButton.Background = new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A));
                SyncToggleButton.Foreground = Brushes.White;
                SyncToggleButton.BorderBrush = new SolidColorBrush(Color.FromRgb(0x15, 0x80, 0x3D));
            }
            else
            {
                SyncToggleButton.ClearValue(Button.BackgroundProperty);
                SyncToggleButton.ClearValue(Button.ForegroundProperty);
                SyncToggleButton.ClearValue(Button.BorderBrushProperty);
            }
        }
        if (SyncSelectAllButton != null)
        {
            SyncSelectAllButton.IsEnabled = allowed.Count > 0;
            SyncSelectAllButton.Content = Loc.T(_syncCtrl.AreAllChecked(allowedIds) ? "DeselectAll" : "SelectAll");
        }

        // Preview targets = what the PC window shows.
        var targets = new List<string>();
        if (_screenOn)
        {
            if (_grid) targets.AddRange(allowedIds);
            else if (sel != null) targets.Add(sel.Id);
        }
        var allTargets = _screenOn ? _popoutTracker.ComputePreviewTargets(targets) : new HashSet<string>(StringComparer.Ordinal);
        if (_remoteMode)
        {
            _tap.SetPreviewTargets(Array.Empty<string>());
            _remote.SetPreviewTargets(allTargets);
        }
        else
        {
            _remote.SetPreviewTargets(Array.Empty<string>());
            _tap.SetPreviewTargets(allTargets);
        }

        string? message = null;
        if (!_screenOn) message = Loc.T("ViewMsgOff");
        else if (_phones.Count == 0) message = Loc.T("ViewMsgNoPhones");
        else if (allowed.Count == 0) message = Loc.T("ViewMsgNoAllowed");
        ViewMessage.Text = message ?? "";
        ViewMessage.Visibility = message != null ? Visibility.Visible : Visibility.Collapsed;
        ViewMessage.Background = message != null ? new SolidColorBrush(Color.FromArgb(0xE0, 0xF4, 0xF4, 0xF4)) : null;
        Panel.SetZIndex(ViewMessage, 10);

        SingleHost.Visibility = !_grid ? Visibility.Visible : Visibility.Collapsed;
        GridScroll.Visibility = _grid ? Visibility.Visible : Visibility.Collapsed;

        if (!_grid)
        {
            if (sel == null || !_screenOn) { SetDevice(_singleTile!, ""); _singleTile!.SetPoppedOut(false); _singleTile!.SetManualRotation(0); _singleTile!.SetOrientation(null); _singleTile!.SetFrame(null); _singleTile.SetOverlay(""); }
            else
            {
                SetDevice(_singleTile!, sel.Id);
                bool popped = _popoutTracker.IsPoppedOut(sel.Id);
                _singleTile!.SetPoppedOut(popped);
                if (!popped)
                {
                    _singleTile!.SetManualRotation(ManualRotationOf(sel.Id));
                    _singleTile!.SetOrientation(sel.Orientation);
                    _frames.TryGetValue(sel.Id, out var f);
                    _singleTile!.SetFrame(f);
                    var (label, _) = StateLabel(sel);
                    _singleTile.SetOverlay(f != null ? "" : sel.Name + "\n" + label + "\n" + sel.Detail + (!_relay.Running ? Loc.T("ViewOverlayStartHint") : ""));
                }
            }
            SelectedChipText.Text = sel == null ? Loc.T("ChipNoPhone") : sel.Index + ". " + sel.Name + " · " + StateLabel(sel).Text;
            SelectedChip.ToolTip = SelectedChipText.Text;
        }
        else
        {
            var ids = allowed.Select(p => p.Id).ToList();
            foreach (var gone in _gridTiles.Keys.Where(k => !ids.Contains(k)).ToList()) { GridPanel.Children.Remove(_gridTiles[gone]); _gridTiles.Remove(gone); }
            foreach (var p in allowed)
            {
                if (!_gridTiles.TryGetValue(p.Id, out var t))
                {
                    t = new PhoneTile(p.Id, compact: true);
                    WireTile(t);
                    _gridTiles[p.Id] = t;
                    GridPanel.Children.Add(t);
                }
                bool popped = _popoutTracker.IsPoppedOut(p.Id);
                t.SetPoppedOut(popped);
                var (label, _) = StateLabel(p);
                t.SetLabel(p.Index + ". " + p.Name + " · " + label + BatterySuffix(p.Id));
                if (!popped)
                {
                    _frames.TryGetValue(p.Id, out var f);
                    t.SetManualRotation(ManualRotationOf(p.Id));
                    t.SetOrientation(p.Orientation);
                    t.SetFrame(_screenOn ? f : null);
                    t.SetOverlay(f != null && _screenOn ? "" : p.Name + "\n" + label);
                }
                t.SetSyncState(_syncCtrl.IsChecked(p.Id), syncOn, p.Id == _selected);
            }
            SelectedChipText.Text = (_remoteMode ? Loc.T("RemoteChipPrefix") : "") + Loc.F("ChipGrid", allowed.Count)
                + (syncOn ? Loc.F("ChipGridSync", checkedCount) : "")
                + (sel != null ? Loc.F("ChipGridSelected", sel.Name) : "");
            SelectedChip.ToolTip = SelectedChipText.Text;
        }
        ArrangeGrid();

        bool canControl = sel != null && IsControlActive;
        foreach (var c in HwButtons.Children.OfType<Button>()) c.IsEnabled = canControl;
        UpdateRotateLabel();
    }

    private bool _gridHooked;

    /// <summary>
    /// Grid view: pick the column count that shows the phones largest (portrait screens are tall, so on a wide pane
    /// one row of 3–4 phones beats 2×2), size the rows to the viewport so up to 6 phones fit without scrolling,
    /// and let 7+ phones scroll with rows of a readable height.
    /// </summary>
    private void ArrangeGrid()
    {
        if (GridPanel == null || GridScroll == null) return;
        if (!_gridHooked)
        {
            _gridHooked = true;
            GridScroll.SizeChanged += (_, _) => ArrangeGrid();
        }
        if (!_grid) return;
        var tiles = GridPanel.Children.OfType<PhoneTile>().ToList();
        int n = Math.Max(1, tiles.Count);
        double vw = GridScroll.ViewportWidth > 0 ? GridScroll.ViewportWidth : GridScroll.ActualWidth;
        double vh = GridScroll.ViewportHeight > 0 ? GridScroll.ViewportHeight : GridScroll.ActualHeight;
        if (vw <= 0 || vh <= 0) { vw = ViewHost.ActualWidth; vh = ViewHost.ActualHeight; }
        if (vw <= 0 || vh <= 0) return;

        // Displayed aspect (width / height) of the screens after rotation; assume portrait until frames arrive.
        var aspects = new List<double>();
        foreach (var t in tiles)
        {
            if (t.FrameAspect is double a) aspects.Add(Math.Abs(t.RotationDegrees) == 90 ? 1 / a : a);
        }
        double aspect = aspects.Count > 0 ? aspects.Average() : 9.0 / 19.5;

        const double tileChrome = 2 * (3 + 2 + 2); // compact tile margin + border + padding, both sides
        double panelW = vw - 4, panelH = vh - 4;
        bool scrolls = n > 6;
        int bestCols = 1; double best = -1;
        for (int cols = 1; cols <= n; cols++)
        {
            int rows = (int)Math.Ceiling(n / (double)cols);
            if (scrolls && rows > 2 && cols < Math.Min(n, 4)) continue; // keep scrolling rows reasonably large
            double cw = panelW / cols - tileChrome, ch = panelH / rows - tileChrome;
            if (cw <= 0 || ch <= 0) continue;
            double shown = Math.Min(cw / aspect, ch); // displayed screen height
            if (shown > best + 0.5) { best = shown; bestCols = cols; }
        }
        int bestRows = (int)Math.Ceiling(n / (double)bestCols);
        GridPanel.Columns = bestCols;
        GridPanel.Rows = bestRows;

        if (!scrolls)
        {
            GridScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            GridPanel.Height = Math.Max(0, vh - GridPanel.Margin.Top - GridPanel.Margin.Bottom);
            foreach (var t in tiles) t.Height = double.NaN; // stretch to the UniformGrid cell
        }
        else
        {
            GridScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            GridPanel.Height = double.NaN;
            double each = Math.Max(200, (vh - 4) / Math.Min(bestRows, 2));
            foreach (var t in tiles) t.Height = each;
        }
    }

    private void OnPreviewVideoReady(string id)
    {
        var slot = _videoSlots.GetOrAdd(id, _ => new UiVideoSlot());
        if (Interlocked.Exchange(ref slot.Pending, 1) != 0) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
        {
            Volatile.Write(ref slot.Pending, 0);
            if (!_screenOn) return;
            try
            {
                bool ok = (_remoteMode ? _remote.CopyPreviewFrame(id, (buf, w, h, stride) =>
                {
                    if (slot.Bitmap == null || slot.Bitmap.PixelWidth != w || slot.Bitmap.PixelHeight != h)
                        slot.Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                    slot.Bitmap.WritePixels(new Int32Rect(0, 0, w, h), buf, stride, 0);
                }) : _tap.CopyPreviewFrame(id, (buf, w, h, stride) =>
                {
                    if (slot.Bitmap == null || slot.Bitmap.PixelWidth != w || slot.Bitmap.PixelHeight != h)
                        slot.Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                    slot.Bitmap.WritePixels(new Int32Rect(0, 0, w, h), buf, stride, 0);
                }));
                if (!ok || slot.Bitmap == null) return;
                _frames[id] = slot.Bitmap;
                ApplyOrientation(id);
                if (_popoutTracker.IsPoppedOut(id))
                {
                    if (_popouts.TryGetValue(id, out var pw)) { pw.Tile.SetFrame(slot.Bitmap); pw.Tile.SetOverlay(""); }
                }
                else
                {
                    if (!_grid && _singleTile != null && _singleTile.DeviceId == id) { _singleTile.SetFrame(slot.Bitmap); _singleTile.SetOverlay(""); }
                    if (_grid && _gridTiles.TryGetValue(id, out var t)) { t.SetFrame(slot.Bitmap); t.SetOverlay(""); }
                }
            }
            catch { }
        });
    }

    /// <summary>Turns the preview upright for the phone's current orientation (landscape games arrive rotated in a portrait frame).</summary>
    private void ApplyOrientation(string id)
    {
        var p = (_remoteMode ? _remote.Snapshot() : _tap.Snapshot()).FirstOrDefault(x => x.Id == id);
        if (p == null) return;
        if (_popouts.TryGetValue(id, out var pw)) pw.Tile.SetOrientation(p.Orientation);
        if (_popoutTracker.ShouldRenderOnBoard(id))
        {
            if (!_grid && _singleTile != null && _singleTile.DeviceId == id) _singleTile.SetOrientation(p.Orientation);
            if (_grid && _gridTiles.TryGetValue(id, out var t)) t.SetOrientation(p.Orientation);
        }
    }

    private void OnPreviewFrame(string id, byte[] png)
    {
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var bmp = new BitmapImage();
                using var ms = new MemoryStream(png, writable: false);
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                _frames[id] = bmp;
                ApplyOrientation(id);
                if (!_screenOn) return;
                if (_popoutTracker.IsPoppedOut(id))
                {
                    if (_popouts.TryGetValue(id, out var pw)) { pw.Tile.SetFrame(bmp); pw.Tile.SetOverlay(""); }
                }
                else
                {
                    if (!_grid && _singleTile != null && _singleTile.DeviceId == id) { _singleTile.SetFrame(bmp); _singleTile.SetOverlay(""); }
                    if (_grid && _gridTiles.TryGetValue(id, out var t)) { t.SetFrame(bmp); t.SetOverlay(""); }
                }
            }
            catch { }
        });
    }

    private void OnPreviewToggle(object sender, RoutedEventArgs e)
    {
        _screenOn = PreviewToggle.IsChecked == true;
        S.PreviewOn = _screenOn;
        try { S.Save(); } catch { }
        Refresh();
    }

    private void SetGrid(bool grid)
    {
        _grid = grid;
        S.GridView = grid;
        try { S.Save(); } catch { }
        Refresh();
    }

    private void OnSingleMode(object sender, RoutedEventArgs e) => SetGrid(false);
    private void OnGridMode(object sender, RoutedEventArgs e) => SetGrid(true);

    // ---------- "가로 보기": manual PC-preview rotation per phone (0 -> -90 -> +90 -> 0) ----------
    private readonly Dictionary<string, int> _manualRotation = new(StringComparer.Ordinal);

    private int ManualRotationOf(string id) => _manualRotation.TryGetValue(id, out var d) ? d : 0;

    private void OnSyncToggle(object sender, RoutedEventArgs e)
    {
        var allowedIds = _phones.Where(p => p.Allowed).Select(p => p.Id).ToList();
        _syncCtrl.ToggleEnabled(allowedIds);
        if (_syncCtrl.Enabled && allowedIds.Count > 1 && !_grid) _grid = true;
        Refresh();
    }

    private void OnSyncSelectAll(object sender, RoutedEventArgs e)
    {
        var allowedIds = _phones.Where(p => p.Allowed).Select(p => p.Id).ToList();
        if (_syncCtrl.AreAllChecked(allowedIds)) _syncCtrl.ClearAll();
        else _syncCtrl.SelectAll(allowedIds);
        Refresh();
    }

    private void OnViewRotate(object sender, RoutedEventArgs e)
    {
        var sel = SelectedInfo();
        var allowedIds = _phones.Where(p => p.Allowed).Select(p => p.Id).ToList();
        var targets = _syncCtrl.ResolveBatchRotationTargets(sel?.Id, allowedIds);
        if (targets.Count == 0) return;
        string basisId = sel != null && targets.Contains(sel.Id) ? sel.Id : targets[0];
        int next = Core.ScreenRotation.NextManualDegrees(ManualRotationOf(basisId));
        ApplyRotationToTargets(targets, next);
        UpdateRotateLabel();
    }

    private void ApplyRotationToTargets(IEnumerable<string> targets, int degrees)
    {
        foreach (var id in targets)
        {
            if (degrees == 0) _manualRotation.Remove(id); else _manualRotation[id] = degrees;
            if (_singleTile != null && _singleTile.DeviceId == id) _singleTile.SetManualRotation(degrees);
            if (_gridTiles.TryGetValue(id, out var t)) t.SetManualRotation(degrees);
            if (_popouts.TryGetValue(id, out var pw)) pw.Tile.SetManualRotation(degrees);
        }
    }

    // ---------- v2.1.2: Pop-out Individual Phone Windows ----------
    private void ReconnectPhone(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || _remoteMode) return;
        _tap.ReconnectPhone(id);
    }

    private ContextMenu BuildPhoneMenu(string id)
    {
        var menu = new ContextMenu();
        var popoutItem = new MenuItem { Header = Loc.T("PopoutMenu") };
        popoutItem.Click += (_, _) => OpenPopout(id);
        var reconnect = new MenuItem { Header = Loc.T("ReconnectMenu") };
        reconnect.Click += (_, _) => ReconnectPhone(id);
        menu.Items.Add(popoutItem);
        menu.Items.Add(reconnect);
        var info = _phones.FirstOrDefault(p => p.Id == id);
        if (info != null)
        {
            var rename = new MenuItem { Header = Loc.T("RenameMenu") };
            rename.Click += (_, _) => RenamePhone(info);
            var unpair = new MenuItem { Header = Loc.T("UnpairMenu") };
            unpair.Click += (_, _) =>
            {
                if (MessageBox.Show(this, Loc.F("UnpairConfirm", info.Name), "iToriBridge", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                ClosePopout(info.Id);
                _tap.Unpair(info.Id);
                _frames.Remove(info.Id);
                _videoSlots.TryRemove(info.Id, out _);
                if (_selected == info.Id) _selected = null;
                _sync.Kick();
                Refresh();
            };
            menu.Items.Add(rename);
            menu.Items.Add(unpair);
        }
        return menu;
    }

    private void OpenPopout(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        if (!_popoutTracker.TryOpen(id))
        {
            FocusPopout(id);
            return;
        }
        var info = _phones.FirstOrDefault(p => p.Id == id);
        string name = info != null ? (info.Index + ". " + info.Name) : id;
        var tile = new PhoneTile(id, compact: false);
        tile.SetPopoutButtonVisible(false);
        WireTile(tile);
        tile.SetManualRotation(ManualRotationOf(id));
        if (info != null) tile.SetOrientation(info.Orientation);
        if (_frames.TryGetValue(id, out var f)) tile.SetFrame(f);

        var pw = new PopoutWindow(id, name, tile);
        pw.UpdateTitle(name + BatterySuffix(id));
        pw.HardwareButtonClicked += (devId, btn) => SendHardwareButtonDirect(devId, btn);
        pw.ReconnectClicked += devId => ReconnectPhone(devId);
        pw.RotateClicked += devId =>
        {
            int next = Core.ScreenRotation.NextManualDegrees(ManualRotationOf(devId));
            ApplyRotationToTargets(new[] { devId }, next);
            UpdateRotateLabel();
        };
        pw.ForwardKey += e => ForwardPhysicalKey(pw.DeviceId, e);
        pw.ForwardKeyUp += e =>
        {
            var key = e.Key == System.Windows.Input.Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key == System.Windows.Input.Key.System) key = e.SystemKey;
            ushort usage = Core.PhoneKeyMap.UsageOf((int)key);
            if (Core.PhoneKeyMap.IsLanguageKey((int)key)) usage = Core.PhoneKeyMap.HidSpace;
            if (usage != 0 && ReleaseHeldKey(usage)) e.Handled = true;
        };
        pw.ReleaseHeldKeys += ReleaseAllHeldKeys;
        pw.Closed += (_, _) =>
        {
            _popouts.Remove(id);
            _popoutTracker.Close(id);
            Refresh();
        };
        _popouts[id] = pw;
        pw.Show();
        Refresh();
    }

    private void FocusPopout(string id)
    {
        if (_popouts.TryGetValue(id, out var pw))
        {
            if (pw.WindowState == WindowState.Minimized) pw.WindowState = WindowState.Normal;
            pw.Activate();
        }
    }

    private void ClosePopout(string id)
    {
        if (_popouts.TryGetValue(id, out var pw))
        {
            try { pw.Close(); } catch { }
        }
        else
        {
            _popoutTracker.Close(id);
        }
    }

    private void CloseAllPopouts()
    {
        foreach (var pw in _popouts.Values.ToList())
        {
            try { pw.Close(); } catch { }
        }
        _popouts.Clear();
        _popoutTracker.Clear();
    }

    /// <summary>Label = what the next click does: 0° 「가로 보기」 → -90° 「반대 가로」 → +90° 「세로 보기」.</summary>
    private void UpdateRotateLabel()
    {
        if (ViewRotateButton == null) return;
        var sel = SelectedInfo();
        ViewRotateButton.Content = Core.ScreenRotation.ManualButtonLabel(sel == null ? 0 : ManualRotationOf(sel.Id));
    }

    private void OnHwButton(object sender, RoutedEventArgs e)
    {
        var sel = SelectedInfo();
        if (sel == null || (sender as FrameworkElement)?.Tag is not string b) return;
        var targets = ResolveActionTargets(sel.Id);
        if (targets.Count == 1)
        {
            ErrorText.Text = SendHardwareButtonDirect(targets[0], b) ? "" : Loc.F("ErrControlNotReady", sel.Name);
        }
        else
        {
            ErrorText.Text = "";
            _syncDispatch.Broadcast(targets, id => SendHardwareButtonDirect(id, b));
        }
    }

    // ---------- Remote PC Viewer Mode (다른 PC에서 로그인해 원격 제어) ----------
    private async Task StartupAsync()
    {
        await LoadAccountAsync();
        await DiscoverRemoteBridgesAsync(allowAutoConnect: true);
        if (!_remoteMode) await StartBridgeAsync();
    }

    private async Task DiscoverRemoteBridgesAsync(bool allowAutoConnect)
    {
        var tok = App.Session?.Token;
        if (tok == null) return;
        try
        {
            var res = await App.Api.GetBridgesAsync(tok);
            if (res.Error == ApiError.Blocked) { OnBlocked(); return; }
            if (res.Error == ApiError.Unauthorized) { OnSignOut(this, new RoutedEventArgs()); return; }
            if (!res.Ok) return;
            if (res.MaxDevices > 0) SetQuota(res.MaxDevices, res.Plan, _allowedHere);

            var remotes = RemoteBridgeDiscovery.FilterRemoteBridges(res.Bridges, BridgeId, MachineHash);
            _remoteBridges = remotes;

            if (_remoteMode && _remote.ActiveBridge != null)
            {
                var updated = remotes.FirstOrDefault(b => string.Equals(b.BridgeId, _remote.ActiveBridge.BridgeId, StringComparison.OrdinalIgnoreCase));
                if (updated != null) _remote.UpdateBridge(updated);
            }
            else if (allowAutoConnect && !_remoteAutoTried)
            {
                _remoteAutoTried = true;
                int localCount = 0;
                try { localCount = _tap.Snapshot().Count; } catch { }
                // Auto-connect to active remote Main PC when this PC has 0 local paired phones (never calls POST /api/bridges!)
                var best = remotes.FirstOrDefault(b => b.Devices.Count > 0) ?? remotes.FirstOrDefault();
                if (localCount == 0 && best != null)
                {
                    EnterRemoteMode(best);
                    return;
                }
            }
            Refresh();
        }
        catch { }
    }

    private void UpdateRemoteBanner()
    {
        if (RemoteBridgeCard == null) return;
        if (_remoteMode && _remote.ActiveBridge is RemoteBridgeInfo active)
        {
            RemoteBridgeCard.Visibility = Visibility.Visible;
            RemoteDot.Fill = _remote.Connected ? Rgb(0x16, 0xA3, 0x4A) : Rgb(0xC4, 0x8A, 0x00);
            RemoteBridgeTitle.Text = Loc.F("RemoteBridgeActiveTitle", active.PcName);
            RemoteBridgeSub.Text = Loc.F("RemoteBridgeSub", active.Host, active.Port, _phones.Count);
            RemoteConnectButton.Content = Loc.T("RemoteDisconnect");
            RemoteConnectButton.Style = (Style)FindResource(typeof(Button));
            return;
        }

        var candidate = _remoteBridges.FirstOrDefault();
        if (candidate != null)
        {
            RemoteBridgeCard.Visibility = Visibility.Visible;
            RemoteDot.Fill = Rgb(0x16, 0xA3, 0x4A);
            RemoteBridgeTitle.Text = Loc.F("RemoteBridgeAvailTitle", candidate.PcName);
            RemoteBridgeSub.Text = Loc.F("RemoteBridgeSub", candidate.Host, candidate.Port, candidate.Devices.Count);
            RemoteConnectButton.Content = Loc.T("RemoteConnect");
            RemoteConnectButton.Style = (Style)FindResource("AccentButton");
        }
        else
        {
            RemoteBridgeCard.Visibility = Visibility.Collapsed;
        }
    }

    private void OnRemoteConnectToggle(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        if (_remoteMode)
        {
            ExitRemoteMode();
            return;
        }
        var target = _remoteBridges.FirstOrDefault();
        if (target == null) { _ = DiscoverRemoteBridgesAsync(allowAutoConnect: false); return; }
        EnterRemoteMode(target);
    }

    private void EnterRemoteMode(RemoteBridgeInfo bridge)
    {
        var tok = App.Session?.Token;
        if (tok == null) return;
        // Non-destructive: stop local bridge sync/hosting so this viewer PC NEVER overwrites or kicks the Main PC!
        _relay.Stop();
        _tap.Stop();
        _sync.Stop();
        _frames.Clear();
        _remoteMode = true;
        _remote.Connect(bridge, tok, _maxDevices);
        _heartbeat.Start();
        if (bridge.Devices.Count > 1) _grid = true;
        ErrorText.Text = "";
        Refresh();
    }

    private void ExitRemoteMode()
    {
        _remoteMode = false;
        _remote.Disconnect();
        _frames.Clear();
        Refresh();
    }

    private void OnPair(object sender, RoutedEventArgs e)
    {
        if (_phones.Count >= 10) { ShowError(Loc.T("ErrMax10Phones")); return; }
        if (!TapSessionManager.EngineReady) { ShowError(Loc.F("ErrEngineCannotPair", TapSessionManager.EngineError ?? "")); return; }
        var w = new PairingWindow(_tap) { Owner = this };
        w.ShowDialog();
        _sync.Kick();
        Refresh();
    }

    private void UpdateEngineText()
    {
        if (EngineText == null) return;
        if (TapEngineNative.Loaded)
        {
            EngineText.Text = Loc.F("EngineLoaded", TapEngineNative.Version, Loc.T(TapEngineNative.Has(TapEngineNative.RequiredPairing) ? "CapAvailable" : "CapUnavailable"), Loc.T(TapEngineNative.Has(TapEngineNative.RequiredLiveControl) ? "CapAvailable" : "CapUnavailable"));
        }
        else EngineText.Text = Loc.T("EngineNotLoaded") + (TapEngineNative.LoadError != null ? " · " + TapEngineNative.LoadError : "");
    }

    // ---------- Network ----------
    private async void OnStartStop(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        if (_remoteMode) { ExitRemoteMode(); await StartBridgeAsync(); return; }
        if (_relay.Running) { StopBridge(); return; }
        await StartBridgeAsync();
    }

    private async Task StartBridgeAsync()
    {
        await _startGate.WaitAsync();
        try
        {
            if (_relay.Running) return;
            var tok = App.Session?.Token;
            if (tok == null) return;
            AdapterAddress a;
            try
            {
                a = NetworkInfo.AutoBind() ?? throw new InvalidOperationException(Loc.T("ErrNoAdapter"));
                if (S.SubPhoneManual && !IPAddress.TryParse(S.TargetAddress, out _)) throw new InvalidOperationException(Loc.T("ErrBadTargetShort"));
                _bind = a;
            }
            catch (Exception ex) { ShowError(ex.Message); Refresh(); return; }
            // 1) Ask the server first: trial accounts may run on one PC only (409 TRIAL_SINGLE_PC).
            var pre = new BridgePayload(BridgeId, Environment.MachineName, a.Address.ToString(), S.Port, "searching", "", _locator.LearnedId, _locator.LearnedAuthTags, null, false, BridgeDefaults.AppVersion, MachineHash, new List<BridgeDevice>());
            var r = await App.Api.SyncBridgeAsync(tok, pre);
            if (r.Error == ApiError.TrialSinglePc) { OnTrialRejected(); return; }
            if (r.Error == ApiError.Blocked) { OnBlocked(); return; }
            if (r.Error == ApiError.Unauthorized) { OnSignOut(this, new RoutedEventArgs()); return; }
            if (r.Ok && r.MaxDevices > 0) SetQuota(r.MaxDevices, r.Plan, r.AllowedDevices);
            // 2) Live engine (pairing/streaming). A failure is shown, but the v1 relay still works.
            try { _tap.Start(); }
            catch (Exception ex) { ErrorText.Text = ex.Message; }
            // 3) One listener on one local IPv4: v1 relay + ITB2 + ITB3.
            try
            {
                _relay.Start(a.Address, S.Port, (port, ct) => port is int p ? _locator.OpenPortAsync(p, ct) : _locator.OpenAsync(ct));
                S.BindAddress = a.Address.ToString();
                try { S.Save(); } catch { }
                _heartbeat.Start();
                _sync.Start();
            }
            catch (Exception ex) { _tap.Stop(); ShowError(ex.Message); }
        }
        finally { _startGate.Release(); Refresh(); }
    }

    private void StopBridge()
    {
        _relay.Stop();
        _tap.Stop();
        _heartbeat.Stop();
        _sync.Stop();
        _bind = NetworkInfo.AutoBind();
        Refresh();
    }

    private async void OnTrialRejected()
    {
        StopBridge();
        await DiscoverRemoteBridgesAsync(allowAutoConnect: false);
        if (_remoteBridges.Count > 0)
        {
            ErrorText.Text = Loc.F("RemoteOtherPcRunning", _remoteBridges[0].PcName);
            Refresh();
            return;
        }
        ShowError(Loc.T("ErrTrialSinglePc"));
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        if (!IsVisible) { try { _tray?.ShowBalloonTip(5000, "iToriBridge", message, Forms.ToolTipIcon.Warning); } catch { } }
        else MessageBox.Show(this, message, "iToriBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void OnBlocked()
    {
        StopBridge();
        MessageBox.Show(this, Loc.T("BlockedStopped"), "iToriBridge", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ---------- Actions ----------
    private async void OnCopy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(AddressValue); } catch { return; }
        var b = (Button)sender;
        b.Content = Loc.T("Copied");
        await Task.Delay(1200);
        b.Content = Loc.T("Copy");
    }

    private void OnQr(object sender, RoutedEventArgs e)
    {
        if (_bind == null) { ShowError(Loc.T("ErrNoUsableNet")); return; }
        new QrWindow(AddressValue) { Owner = this }.ShowDialog();
    }

    private void OnLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedIndex < 0) return;
        Loc.I.Language = Loc.Choices[LanguageBox.SelectedIndex].Lang;
        S.Language = Loc.I.Language;
        S.Save();
    }

    private void OnLanguageChanged()
    {
        FillModeBox();
        _singleTile?.RefreshLanguage();
        foreach (var tile in _gridTiles.Values) tile.RefreshLanguage();
        foreach (var pw in _popouts.Values) pw.RefreshLanguage();
        if (CopyButton != null) CopyButton.Content = Loc.T("Copy");
        Refresh();
    }

    // ---------- Auto-Update ----------
    private bool _updatePopupOpen;

    private async Task CheckForUpdatesBackgroundAsync()
    {
        if (!AutoUpdater.SelfUpdateEnabled) return;
        try
        {
            await Task.Delay(3500);
            var release = await AutoUpdater.CheckLatestReleaseAsync(BridgeDefaults.AppVersion);
            if (!AutoUpdater.ShouldNotify(release, BridgeDefaults.AppVersion, S.SkippedUpdateVersion, ignoreSkipped: false)) return;
            await Dispatcher.InvokeAsync(() => ShowUpdatePopup(release!));
        }
        catch { }
    }

    private async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        if (CheckUpdateButton == null) return;
        if (!AutoUpdater.SelfUpdateEnabled)
        {
            UpdateStatusText.Foreground = (Brush)FindResource("InkSecondary");
            UpdateStatusText.Text = Loc.T("StoreUpdatesManaged");
            UpdateStatusText.Visibility = Visibility.Visible;
            return;
        }
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusText.Foreground = (Brush)FindResource("InkSecondary");
        UpdateStatusText.Text = Loc.T("CheckingUpdates");
        UpdateStatusText.Visibility = Visibility.Visible;
        try
        {
            var release = await AutoUpdater.CheckLatestReleaseAsync(BridgeDefaults.AppVersion);
            if (release == null)
            {
                UpdateStatusText.Foreground = (Brush)FindResource("Bad");
                UpdateStatusText.Text = Loc.T("UpdateCheckFailed");
            }
            else if (AutoUpdater.ShouldNotify(release, BridgeDefaults.AppVersion, S.SkippedUpdateVersion, ignoreSkipped: true))
            {
                UpdateStatusText.Visibility = Visibility.Collapsed;
                ShowUpdatePopup(release);
            }
            else
            {
                UpdateStatusText.Foreground = (Brush)FindResource("Good");
                UpdateStatusText.Text = Loc.F("UpToDate", BridgeDefaults.AppVersion);
            }
        }
        catch
        {
            UpdateStatusText.Foreground = (Brush)FindResource("Bad");
            UpdateStatusText.Text = Loc.T("UpdateCheckFailed");
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private void ShowUpdatePopup(ReleaseInfo release)
    {
        if (!AutoUpdater.SelfUpdateEnabled) return;
        if (_updatePopupOpen) return;
        _updatePopupOpen = true;
        try
        {
            var w = new UpdateWindow(release, ExitApp) { Owner = this };
            w.ShowDialog();
        }
        finally
        {
            _updatePopupOpen = false;
        }
    }

    // ---------- Store (MSIX) build: "Start with Windows" via the manifest StartupTask ----------
    private bool _storeAutoStartSyncing;

    private async Task InitStoreStartupAsync()
    {
        try
        {
            if (!AutoStart.CanToggleInApp) { AutoStartBox.IsEnabled = false; return; }
            var on = await AutoStart.GetStoreEnabledAsync();
            if (on is bool b)
            {
                _storeAutoStartSyncing = true;
                AutoStartBox.IsChecked = b;
                S.AutoStart = b;
                _storeAutoStartSyncing = false;
            }
        }
        catch { }
    }

    private async Task ApplyStoreAutoStartAsync(bool enabled)
    {
        if (_storeAutoStartSyncing) return;
        try
        {
            bool actual = await AutoStart.ApplyAsync(enabled);
            if (actual != enabled)
            {
                _storeAutoStartSyncing = true;
                AutoStartBox.IsChecked = actual;
                _storeAutoStartSyncing = false;
            }
            S.AutoStart = actual;
            S.Save();
        }
        catch { }
    }

    // ---------- Settings ----------
    private void LoadSettingsFields()
    {
        FillModeBox();
        TargetBox.Text = S.TargetAddress ?? "";
        TargetPortBox.Text = S.TargetPort.ToString();
        PortBox.Text = S.Port.ToString();
        AutoStartBox.IsChecked = S.AutoStart;
        StartMinBox.IsChecked = S.StartMinimized;
        CloseToTrayBox.IsChecked = S.CloseToTray;
    }

    private bool _fillingMode;
    private void FillModeBox()
    {
        _fillingMode = true;
        int idx = ModeBox.SelectedIndex >= 0 ? ModeBox.SelectedIndex : (S.SubPhoneManual ? 1 : 0);
        ModeBox.Items.Clear();
        ModeBox.Items.Add(Loc.T("ModeAuto"));
        ModeBox.Items.Add(Loc.T("ModeManual"));
        ModeBox.SelectedIndex = idx;
        _fillingMode = false;
        UpdateManualFields();
    }

    private void UpdateManualFields()
    {
        bool manual = ModeBox.SelectedIndex == 1;
        TargetBox.IsEnabled = TargetPortBox.IsEnabled = manual;
    }

    private void OnModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingMode) return;
        UpdateManualFields();
    }

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        S.AutoStart = AutoStartBox.IsChecked == true;
        S.StartMinimized = StartMinBox.IsChecked == true;
        S.CloseToTray = CloseToTrayBox.IsChecked == true;
        if (StoreBuild.IsStore)
        {
            _ = ApplyStoreAutoStartAsync(S.AutoStart);
            return;
        }
        try { AutoStart.Apply(S.AutoStart); } catch { }
        S.Save();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        SettingsMessage.Foreground = (Brush)FindResource("InkSecondary");
        bool manual = ModeBox.SelectedIndex == 1;
        var t = TargetBox.Text.Trim();
        if (manual && t.Length == 0) { SettingsMessage.Foreground = (Brush)FindResource("Bad"); SettingsMessage.Text = Loc.T("ErrBadTarget"); return; }
        if (t.Length > 0 && (!IPAddress.TryParse(t, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || ip.Equals(IPAddress.Any)))
        { SettingsMessage.Foreground = (Brush)FindResource("Bad"); SettingsMessage.Text = Loc.T("ErrBadTarget"); return; }
        if (!int.TryParse(PortBox.Text, out var port) || port is < 1024 or > 65535 || !int.TryParse(TargetPortBox.Text, out var tport) || tport is < 1 or > 65535)
        { SettingsMessage.Foreground = (Brush)FindResource("Bad"); SettingsMessage.Text = Loc.T("ErrPort"); return; }
        bool portChanged = S.Port != port;
        S.SubPhoneManual = manual;
        S.TargetAddress = t.Length > 0 ? t : null;
        S.Port = port;
        S.TargetPort = tport;
        S.Save();
        SettingsMessage.Text = Loc.T(portChanged && _relay.Running ? "SavedPortRestart" : "Saved");
        _locator.Rescan();
        Refresh();
    }

    private void OnSignOut(object sender, RoutedEventArgs e)
    {
        if (_exiting) return;
        if (_remoteMode) ExitRemoteMode();
        StopBridge();
        _tokens.Reset();
        App.SignOut();
        _exiting = true;
        _tray?.Dispose();
        App.ShowLogin();
        Close();
    }

    // ---------- Tray ----------
    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Loc.T("TrayOpen"), null, (_, _) => ShowFromTray());
        menu.Items.Add(Loc.T("Start"), null, (_, _) => Dispatcher.BeginInvoke(() => OnStartStop(this, new RoutedEventArgs())));
        menu.Items.Add(Loc.T("Exit"), null, (_, _) => Dispatcher.BeginInvoke(ExitApp));
        System.Drawing.Icon icon;
        try { icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/Assets/iToriBridge.ico"))!.Stream); }
        catch { icon = System.Drawing.SystemIcons.Application; }
        _tray = new Forms.NotifyIcon { Icon = icon, Visible = true, ContextMenuStrip = menu, Text = "iToriBridge v2.1" };
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    public void StartInTray() { /* window stays hidden; tray icon is already visible */ }

    private void ShowFromTray() => Dispatcher.BeginInvoke(() => { Show(); WindowState = WindowState.Normal; Activate(); Refresh(); });
    public void ShowFromOutside() => ShowFromTray();
    private void OnHide(object sender, RoutedEventArgs e) => Hide();

    protected override void OnStateChanged(EventArgs e) { base.OnStateChanged(e); Refresh(); }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); Refresh(); }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting && S.CloseToTray) { e.Cancel = true; Hide(); return; }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        CloseAllPopouts();
        Loc.I.LanguageChanged -= OnLanguageChanged;
        _netTimer.Stop();
        _remoteTimer.Stop();
        _remote.Dispose();
        _locator.Dispose();
        _relay.Stop();
        _tap.Dispose();
        _heartbeat.Dispose();
        _sync.Dispose();
        _tray?.Dispose();
        if (_exiting && App.Session == null) return; // switched to the login window
        Application.Current.Shutdown();
        base.OnClosed(e);
    }

    private void ExitApp() { _exiting = true; Close(); }
}
