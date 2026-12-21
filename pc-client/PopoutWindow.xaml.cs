using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using IToriBridge.Core;

namespace IToriBridge;

public partial class PopoutWindow : Window
{
    public string DeviceId { get; }
    public PhoneTile Tile { get; }

    public event Action<string, string>? HardwareButtonClicked;
    public event Action<string>? RotateClicked;
    public event Action<string>? ReturnRequested;
    public event Action<string>? ReconnectClicked;
    public event Action<KeyEventArgs>? ForwardKey;
    public event Action<KeyEventArgs>? ForwardKeyUp;
    public event Action? ReleaseHeldKeys;

    private bool _fullscreen;
    private WindowStyle _savedStyle = WindowStyle.SingleBorderWindow;
    private WindowState _savedState = WindowState.Normal;
    private ResizeMode _savedResize = ResizeMode.CanResize;
    private Rect _savedBounds;

    public PopoutWindow(string deviceId, string phoneName, PhoneTile tile)
    {
        InitializeComponent();
        DeviceId = deviceId;
        Tile = tile;
        TileHost.Child = tile;
        UpdateTitle(phoneName);
        RefreshLanguage();
        PreviewKeyDown += OnPopoutKeyDown;
        PreviewKeyUp += OnPopoutKeyUp;
        Deactivated += (_, _) => ReleaseHeldKeys?.Invoke();
        Closed += (_, _) => ReleaseHeldKeys?.Invoke();
    }

    public void UpdateTitle(string phoneName)
    {
        Title = phoneName + " · iToriBridge";
        TitleText.Text = phoneName;
    }

    public void RefreshLanguage()
    {
        VolUpBtn.ToolTip = Loc.T("VolUp");
        VolDownBtn.ToolTip = Loc.T("VolDown");
        RotateBtn.ToolTip = Loc.T("RotateLandscape");
        ReconnectBtn.ToolTip = Loc.T("ReconnectTip");
        FullscreenBtn.Content = Loc.T(_fullscreen ? "PopoutExitFullscreen" : "PopoutFullscreen");
        ReturnBtn.Content = Loc.T("PopoutReturn");
        Tile.RefreshLanguage();
    }

    public void SetFrame(ImageSource? frame) => Tile.SetFrame(frame);

    private void OnPopoutKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _fullscreen)
        {
            SetFullscreen(false);
            e.Handled = true;
        }
        else
        {
            ForwardKey?.Invoke(e);
        }
    }

    private void OnPopoutKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11 || e.Key == Key.Escape) return;
        ForwardKeyUp?.Invoke(e);
    }

    public void ToggleFullscreen() => SetFullscreen(!_fullscreen);

    public void SetFullscreen(bool on)
    {
        if (_fullscreen == on) return;
        _fullscreen = on;
        if (on)
        {
            _savedStyle = WindowStyle;
            _savedState = WindowState;
            _savedResize = ResizeMode;
            _savedBounds = new Rect(Left, Top, Width, Height);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = _savedStyle;
            ResizeMode = _savedResize;
            if (_savedBounds.Width > 0 && _savedBounds.Height > 0)
            {
                Left = _savedBounds.Left;
                Top = _savedBounds.Top;
                Width = _savedBounds.Width;
                Height = _savedBounds.Height;
            }
            WindowState = _savedState;
        }
        RefreshLanguage();
    }

    private void OnVolUp(object sender, RoutedEventArgs e) => HardwareButtonClicked?.Invoke(DeviceId, "volUp");
    private void OnVolDown(object sender, RoutedEventArgs e) => HardwareButtonClicked?.Invoke(DeviceId, "volDown");
    private void OnReconnect(object sender, RoutedEventArgs e) => ReconnectClicked?.Invoke(DeviceId);
    private void OnRotate(object sender, RoutedEventArgs e) => RotateClicked?.Invoke(DeviceId);
    private void OnToggleFullscreen(object sender, RoutedEventArgs e) => ToggleFullscreen();
    private void OnReturnToBoard(object sender, RoutedEventArgs e)
    {
        ReturnRequested?.Invoke(DeviceId);
        Close();
    }
}
