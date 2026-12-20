using System.Windows;
using System.Windows.Media;
using IToriBridge.Core;

namespace IToriBridge;

/// <summary>Modal "+ 새 폰 페어링": runs one Pairable Host attempt and shows the 6-digit PIN.</summary>
public partial class PairingWindow : Window
{
    private readonly TapSessionManager _tap;
    private bool _finished;

    public PairingWindow(TapSessionManager tap)
    {
        InitializeComponent();
        _tap = tap;
        _tap.PairingCode += OnCode;
        _tap.PairingStatus += OnStatus;
        Loaded += (_, _) => Begin();
    }

    private void Begin()
    {
        _finished = false;
        PinText.Text = "- - - - - -";
        Busy.Visibility = Visibility.Visible;
        RetryButton.Visibility = Visibility.Collapsed;
        CloseButton.Content = Loc.T("Cancel");
        StatusText.Foreground = (Brush)FindResource("InkSecondary");
        try { _tap.StartPairing(); }
        catch (Exception ex) { Fail(ex.Message); }
    }

    private void OnCode(string pin) => Dispatcher.BeginInvoke(() =>
    {
        var p = pin.Trim();
        PinText.Text = p.Length == 6 ? p[..3] + " " + p[3..] : p;
    });

    private void OnStatus(string text, bool? done) => Dispatcher.BeginInvoke(() =>
    {
        StatusText.Text = text;
        if (done == true)
        {
            _finished = true;
            Busy.Visibility = Visibility.Collapsed;
            StatusText.Foreground = (Brush)FindResource("Good");
            StatusText.Text = Loc.T("PairDoneMsg");
            CloseButton.Content = Loc.T("Close");
        }
        else if (done == false) Fail(text);
    });

    private void Fail(string text)
    {
        _finished = true;
        Busy.Visibility = Visibility.Collapsed;
        StatusText.Foreground = (Brush)FindResource("Bad");
        StatusText.Text = text;
        RetryButton.Visibility = Visibility.Visible;
        CloseButton.Content = Loc.T("Close");
    }

    private void OnRetry(object sender, RoutedEventArgs e) => Begin();
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        _tap.PairingCode -= OnCode;
        _tap.PairingStatus -= OnStatus;
        if (!_finished || _tap.Pairing) _tap.CancelPairing();
        base.OnClosed(e);
    }
}
