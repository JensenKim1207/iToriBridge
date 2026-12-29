using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IToriBridge;

/// <summary>
/// One live phone screen. Mouse down/drag/up on the image → touch phases 0/1/2 with x, y normalized to 0..65535 over the shown image.
/// Keyboard input goes to the phone while the tile has focus (click it once).
/// Includes a Multi-Sync checkbox pill in the top-right corner for simultaneous control.
/// </summary>
public sealed class PhoneTile : Border
{
    public string DeviceId { get; private set; }
    private readonly Image _img = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
    private readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 5, 8, 5), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _labelBack = new() { Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x11, 0x18, 0x27)), CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand };
    private readonly TextBlock _syncLabel = new() { Text = Core.Loc.T("TileSync"), Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) };
    private readonly CheckBox _syncCheck = new() { Foreground = Brushes.White, Focusable = false, VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
    private readonly Border _syncBack = new() { Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x11, 0x18, 0x27)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(7, 3, 8, 3), Cursor = Cursors.Hand };
    private readonly Border _popoutBtn = new() { Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x11, 0x18, 0x27)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 3, 7, 3), Cursor = Cursors.Hand, ToolTip = Core.Loc.T("PopoutButtonTip") };
    private readonly Border _reconnectBtn = new() { Background = new SolidColorBrush(Color.FromArgb(0xD9, 0x11, 0x18, 0x27)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = Core.Loc.T("ReconnectTip") };
    private readonly TextBlock _reconnectIcon = new() { Text = "↻", Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _popoutIcon = new() { Text = "↗", Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _overlay = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)), FontSize = 13, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
    private readonly StackPanel _popoutOverlay = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(12) };
    private readonly TextBlock _popoutText = new() { Text = Core.Loc.T("PopoutPlaceholder"), Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)), FontSize = 13, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
    private readonly Button _popoutFocusBtn = new() { Content = Core.Loc.T("PopoutFocus"), Height = 26, MinWidth = 0, Padding = new Thickness(10, 0, 10, 0), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
    private readonly Button _popoutReturnBtn = new() { Content = Core.Loc.T("PopoutReturn"), Height = 26, MinWidth = 0, Padding = new Thickness(10, 0, 10, 0), FontSize = 11 };
    private bool _poppedOut;
    private bool _down;
    private bool _settingSync;
    private bool _syncChecked;
    private bool _syncEnabled;
    private bool _selected;
    private readonly RotateTransform _rotate = new(0);
    private string _orientation = "portrait";
    private int _degrees;
    private int _manual;
    private long _lastMove;
    private readonly bool _compact;

    private static readonly SolidColorBrush SyncBorderBrush = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    private static readonly SolidColorBrush SyncPillActive = new(Color.FromArgb(0xE6, 0x15, 0x80, 0x3D));
    private static readonly SolidColorBrush SyncPillChecked = new(Color.FromArgb(0xE6, 0x00, 0x67, 0xC0));
    private static readonly SolidColorBrush SyncPillIdle = new(Color.FromArgb(0xD9, 0x11, 0x18, 0x27));
    private static readonly SolidColorBrush SyncPillBorderIdle = new(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush SyncPillBorderActive = new(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));

    /// <summary>(tile, phase 0..3, x, y)</summary>
    public event Action<PhoneTile, int, int, int>? Touch;
    public event Action<PhoneTile>? Picked;
    public event Action<PhoneTile, string>? Typed;
    /// <summary>(tile, HID usage, HID modifier bitmap: 0x01 Left Ctrl, 0x02 Left Shift)</summary>
    public event Action<PhoneTile, ushort, byte>? KeyUsage;
    /// <summary>(tile, isChecked) fired when the user toggles the Multi-Sync checkbox on this tile.</summary>
    public event Action<PhoneTile, bool>? SyncToggled;
    public event Action<PhoneTile>? PopoutRequested;
    public event Action<PhoneTile>? ReconnectRequested;
    public event Action<PhoneTile>? ScreenContextMenuRequested;
    public event Action<PhoneTile>? PopoutFocusRequested;
    public event Action<PhoneTile>? PopoutReturnRequested;

    public PhoneTile(string deviceId, bool compact)
    {
        DeviceId = deviceId;
        _compact = compact;
        FlowDirection = FlowDirection.LeftToRight;
        Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
        CornerRadius = new CornerRadius(compact ? 10 : 18);
        BorderThickness = new Thickness(compact ? 2 : 0);
        BorderBrush = Brushes.Transparent;
        Padding = new Thickness(compact ? 4 : 8);
        Margin = new Thickness(compact ? 3 : 0);
        Focusable = true;
        // Turn off the Windows Korean IME on the phone screen so physical keys arrive as plain ASCII in TextInput
        // even when Windows is in 한글 mode; the iPhone's own keyboard language decides Korean/English.
        InputMethod.SetIsInputMethodEnabled(this, false);
        InputMethod.SetPreferredImeState(this, InputMethodState.Off);
        FocusVisualStyle = null;
        RenderOptions.SetBitmapScalingMode(_img, BitmapScalingMode.HighQuality);
        var g = new Grid();
        g.Children.Add(_overlay);
        g.Children.Add(_img);

        // Pop-out placeholder overlay (<팝업 표시 중>) — shown instead of video while popped out
        _popoutOverlay.Children.Add(_popoutText);
        var popActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        popActions.Children.Add(_popoutFocusBtn);
        popActions.Children.Add(_popoutReturnBtn);
        _popoutOverlay.Children.Add(popActions);
        g.Children.Add(_popoutOverlay);

        // Top non-overlapping header bar: Col 0 (*) = title pill (ellipsizes), Col 1 (Auto) = Sync + ↗ Popout pills
        var topBar = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _labelBack.Child = _label;
        Grid.SetColumn(_labelBack, 0);
        topBar.Children.Add(_labelBack);

        var rightPills = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _syncCheck.Content = null;
        _syncCheck.ToolTip = Core.Loc.T("TileSync");
        _syncBack.ToolTip = Core.Loc.T("TileSync");
        _syncBack.Padding = new Thickness(6, 3, 4, 3);
        _syncBack.Child = _syncCheck;
        rightPills.Children.Add(_syncBack);
        _reconnectBtn.Child = _reconnectIcon;
        rightPills.Children.Add(_reconnectBtn);
        _popoutBtn.Child = _popoutIcon;
        rightPills.Children.Add(_popoutBtn);
        Grid.SetColumn(rightPills, 1);
        topBar.Children.Add(rightPills);
        g.Children.Add(topBar);

        Child = g;
        _labelBack.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        _syncBack.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        _popoutBtn.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        _reconnectBtn.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        if (compact) MinHeight = 120;

        _syncCheck.Checked += (_, _) => { if (!_settingSync) SyncToggled?.Invoke(this, true); };
        _syncCheck.Unchecked += (_, _) => { if (!_settingSync) SyncToggled?.Invoke(this, false); };
        _syncBack.MouseLeftButtonDown += (_, e) => { e.Handled = true; };
        _popoutBtn.MouseLeftButtonDown += (_, e) => { e.Handled = true; };
        _reconnectBtn.MouseLeftButtonDown += (_, e) => { e.Handled = true; };
        _reconnectBtn.MouseLeftButtonUp += (_, e) => { e.Handled = true; ReconnectRequested?.Invoke(this); };
        PreviewMouseRightButtonUp += (_, e) =>
        {
            ScreenContextMenuRequested?.Invoke(this);
            e.Handled = true;
        };
        _popoutBtn.MouseLeftButtonUp += (_, e) => { e.Handled = true; PopoutRequested?.Invoke(this); };
        _labelBack.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Picked?.Invoke(this);
        };
        _labelBack.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (e.ClickCount >= 2) PopoutRequested?.Invoke(this);
        };
        _popoutFocusBtn.Click += (_, _) => PopoutFocusRequested?.Invoke(this);
        _popoutReturnBtn.Click += (_, _) => PopoutReturnRequested?.Invoke(this);

        _img.MouseLeftButtonDown += OnDown;
        _img.MouseMove += OnMove;
        _img.MouseLeftButtonUp += OnUp;
        _img.LostMouseCapture += (_, _) => { if (_down) { _down = false; Touch?.Invoke(this, 3, 0, 0); } };
        MouseLeftButtonDown += (_, e) =>
        {
            Focus();
            Picked?.Invoke(this);
            if (e.ClickCount >= 2 && _compact && !ReferenceEquals(e.OriginalSource, _img))
                PopoutRequested?.Invoke(this);
        };
        // Fallback for characters that have no physical-key mapping (sent as text). Mapped keys are handled in
        // MainWindow.OnWindowPreviewKeyDown, which suppresses their TextInput, so nothing is typed twice.
        PreviewTextInput += (_, e) =>
        {
            if (string.IsNullOrEmpty(e.Text)) return;
            Typed?.Invoke(this, e.Text);
            e.Handled = true;
        };
        PreviewKeyDown += OnKey;
        PreviewMouseWheel += OnWheel;
    }

    public void Rebind(string deviceId)
    {
        if (DeviceId == deviceId) return;
        if (_down) { _down = false; _img.ReleaseMouseCapture(); }
        DeviceId = deviceId;
    }

    /// <summary>Width / height of the raw frame before rotation, or null if no frame yet.</summary>
    public double? FrameAspect => _img.Source is BitmapSource b && b.PixelHeight > 0 ? b.PixelWidth / (double)b.PixelHeight : null;

    /// <summary>Current preview rotation in degrees (0, -90, 90, 180).</summary>
    public int RotationDegrees => _degrees;

    public void SetPopoutButtonVisible(bool visible) => _popoutBtn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    public void SetPoppedOut(bool poppedOut)
    {
        if (_poppedOut == poppedOut) return;
        _poppedOut = poppedOut;
        if (poppedOut)
        {
            _img.Source = null;
            _img.Visibility = Visibility.Collapsed;
            _overlay.Visibility = Visibility.Collapsed;
            _popoutOverlay.Visibility = Visibility.Visible;
        }
        else
        {
            _popoutOverlay.Visibility = Visibility.Collapsed;
            _img.Visibility = Visibility.Visible;
            _overlay.Visibility = _img.Source == null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetFrame(ImageSource? frame)
    {
        if (_poppedOut)
        {
            if (_img.Source != null) _img.Source = null;
            return;
        }
        if (!ReferenceEquals(_img.Source, frame)) _img.Source = frame;
        ApplyRotation();
        _overlay.Visibility = frame == null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Turns the preview upright when a landscape game arrives rotated inside a portrait video frame.</summary>
    public void SetOrientation(string? orientation)
    {
        var o = string.IsNullOrEmpty(orientation) ? "portrait" : orientation;
        if (o == _orientation) return;
        _orientation = o;
        ApplyRotation();
    }

    /// <summary>Manual preview rotation override from 「가로 보기」 (0 = automatic, -90 = CCW, +90 = CW).</summary>
    public void SetManualRotation(int degrees)
    {
        int d = degrees is -90 or 90 ? degrees : 0;
        if (d == _manual) return;
        _manual = d;
        ApplyRotation();
    }

    private void ApplyRotation()
    {
        var src = _img.Source;
        int fw = src?.Width > 0 ? (int)Math.Round(src.Width) : 0;
        int fh = src?.Height > 0 ? (int)Math.Round(src.Height) : 0;
        uint o = _orientation switch { "portrait" => 1u, "portraitUpsideDown" => 2u, "landscapeLeft" => 3u, "landscapeRight" => 4u, _ => 0u };
        int deg = src == null ? 0 : _manual != 0 ? _manual : Core.ScreenRotation.ClockwiseDegrees(o, fw, fh);
        if (deg == _degrees) return;
        _degrees = deg;
        _rotate.Angle = deg;
        // LayoutTransform turns the layout box too (w/h swap at ±90°), so Stretch=Uniform fits the upright picture.
        _img.LayoutTransform = deg == 0 ? Transform.Identity : _rotate;
    }

    public void SetLabel(string text) => _label.Text = text;
    public void RefreshLanguage()
    {
        _syncCheck.ToolTip = Core.Loc.T("TileSync");
        _syncBack.ToolTip = Core.Loc.T("TileSync");
        _popoutBtn.ToolTip = Core.Loc.T("PopoutButtonTip");
        _popoutText.Text = Core.Loc.T("PopoutPlaceholder");
        _popoutFocusBtn.Content = Core.Loc.T("PopoutFocus");
        _popoutReturnBtn.Content = Core.Loc.T("PopoutReturn");
    }
    public void SetOverlay(string text) { _overlay.Text = text; _overlay.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible; }
    public void SetSelected(bool on) { _selected = on; UpdateChrome(); }

    public void SetSyncState(bool isChecked, bool syncEnabled, bool isSelected)
    {
        _syncChecked = isChecked;
        _syncEnabled = syncEnabled;
        _selected = isSelected;
        _settingSync = true;
        _syncCheck.IsChecked = isChecked;
        _settingSync = false;
        UpdateChrome();
    }

    private void UpdateChrome()
    {
        if (!_compact) return;
        _syncBack.Background = _syncChecked
            ? (_syncEnabled ? SyncPillActive : SyncPillChecked)
            : SyncPillIdle;
        _syncBack.BorderBrush = _syncChecked ? SyncPillBorderActive : SyncPillBorderIdle;
        if (_syncChecked && _syncEnabled)
        {
            BorderBrush = SyncBorderBrush;
            BorderThickness = new Thickness(2.5);
        }
        else if (_selected)
        {
            BorderBrush = (Brush)Application.Current.FindResource("Accent");
            BorderThickness = new Thickness(2);
        }
        else
        {
            BorderBrush = Brushes.Transparent;
            BorderThickness = new Thickness(2);
        }
    }

    private (int X, int Y) Map(MouseEventArgs e)
    {
        var p = e.GetPosition(_img);
        var (nx, ny) = Core.MultiSyncController.NormalizeDisplayedPoint(p.X, p.Y, _img.ActualWidth, _img.ActualHeight);
        return Core.MultiSyncController.ToProtocolCoords(nx, ny);
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (_img.Source == null) return;
        Focus();
        Picked?.Invoke(this);
        _down = true;
        _img.CaptureMouse();
        var (x, y) = Map(e);
        Touch?.Invoke(this, 0, x, y);
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_down) return;
        var now = Environment.TickCount64;
        if (now - _lastMove < 16) return; // ~60 moves/s max
        _lastMove = now;
        var (x, y) = Map(e);
        Touch?.Invoke(this, 1, x, y);
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_down) return;
        _down = false;
        var (x, y) = Map(e);
        Touch?.Invoke(this, 2, x, y);
        _img.ReleaseMouseCapture();
        e.Handled = true;
    }

    /// <summary>(tile, wheel delta in WPF units, 120 = one notch; positive = wheel away from user = scroll up)</summary>
    public event Action<PhoneTile, int>? Wheel;

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_img.Source == null || e.Delta == 0) return;
        Focus();
        Picked?.Invoke(this);
        Wheel?.Invoke(this, e.Delta);
        e.Handled = true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // Key forwarding is done once, for the whole window, in MainWindow.OnWindowPreviewKeyDown (physical keys).
    }
}
