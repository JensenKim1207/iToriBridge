using System.Diagnostics;
using System.Windows;
using IToriBridge.Core;

namespace IToriBridge;

public partial class UpdateWindow : Window
{
    private readonly ReleaseInfo _release;
    private readonly Action _onBeforeRestart;
    private CancellationTokenSource? _cts;
    private bool _busy;

    public bool Skipped { get; private set; }

    public UpdateWindow(ReleaseInfo release, Action onBeforeRestart)
    {
        InitializeComponent();
        _release = release;
        _onBeforeRestart = onBeforeRestart;
        RefreshTexts();
        if (StoreBuild.IsStore) OpenReleasesButton.Visibility = Visibility.Collapsed;
        Loc.I.LanguageChanged += RefreshTexts;
        Closed += (_, _) =>
        {
            Loc.I.LanguageChanged -= RefreshTexts;
            try { _cts?.Cancel(); } catch { }
            _cts?.Dispose();
        };
    }

    private void RefreshTexts()
    {
        VersionText.Text = Loc.F("UpdateVersionCompare", BridgeDefaults.AppVersion, _release.Version);
        var summary = AutoUpdater.SummarizeReleaseNotes(_release.ReleaseNotes, Loc.CurrentLang);
        NotesText.Text = string.IsNullOrWhiteSpace(summary) ? Loc.T("UpdateNoNotes") : summary;
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        Skipped = true;
        App.Settings.SkippedUpdateVersion = _release.TagName;
        App.Settings.Save();
        Close();
    }

    private void OnLater(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            try { _cts?.Cancel(); } catch { }
            return;
        }
        Close();
    }

    private void OnOpenReleases(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = _release.HtmlUrl, UseShellExecute = true });
        }
        catch { }
    }

    private async void OnUpdateNow(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (!AutoUpdater.SelfUpdateEnabled) { Close(); return; } // Store build: updates come from the Microsoft Store
        _busy = true;
        _cts = new CancellationTokenSource();
        UpdateNowButton.IsEnabled = false;
        SkipButton.IsEnabled = false;
        LaterButton.Content = Loc.T("Cancel");
        ErrorPanel.Visibility = Visibility.Collapsed;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadBar.IsIndeterminate = true;
        ProgressText.Text = Loc.F("UpdateDownloadingIndet", "0.0");

        try
        {
            var progress = new Progress<(long Received, long Total, int Percent, bool Verifying)>(p =>
            {
                if (p.Verifying)
                {
                    DownloadBar.IsIndeterminate = true;
                    ProgressText.Text = Loc.T("UpdateVerifying");
                }
                else if (p.Percent >= 0 && p.Total > 0)
                {
                    DownloadBar.IsIndeterminate = false;
                    DownloadBar.Value = p.Percent;
                    ProgressText.Text = Loc.F("UpdateDownloading", p.Percent,
                        (p.Received / (1024.0 * 1024.0)).ToString("0.0"),
                        (p.Total / (1024.0 * 1024.0)).ToString("0.0"));
                }
                else
                {
                    DownloadBar.IsIndeterminate = true;
                    ProgressText.Text = Loc.F("UpdateDownloadingIndet", (p.Received / (1024.0 * 1024.0)).ToString("0.0"));
                }
            });

            var downloadedPath = await AutoUpdater.DownloadAndVerifyAsync(_release, BridgeDefaults.AppVersion, progress, _cts.Token);
            DownloadBar.IsIndeterminate = true;
            ProgressText.Text = Loc.T("UpdateApplying");

            var currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe))
                throw new InvalidOperationException("Cannot determine current executable path.");

            var plan = AutoUpdater.BuildPatchScript(Environment.ProcessId, currentExe, downloadedPath, _release.ExeAssetName);
            AutoUpdater.LaunchPatchScript(plan);
            _onBeforeRestart();
            Close();
        }
        catch (OperationCanceledException)
        {
            _busy = false;
            UpdateNowButton.IsEnabled = true;
            SkipButton.IsEnabled = true;
            LaterButton.Content = Loc.T("UpdateLater");
            ProgressPanel.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            _busy = false;
            UpdateNowButton.IsEnabled = true;
            SkipButton.IsEnabled = true;
            LaterButton.Content = Loc.T("UpdateLater");
            ProgressPanel.Visibility = Visibility.Collapsed;
            ErrorText.Text = Loc.F("UpdateFailed", ex.Message);
            ErrorPanel.Visibility = Visibility.Visible;
        }
    }
}
