using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using IToriBridge.Core;

namespace IToriBridge;

public partial class App : System.Windows.Application
{
    /// <summary>Machine-wide single instance: a copied or renamed exe, another Windows user session, or v1.x cannot run a second bridge.</summary>
    public const string MutexName = @"Global\iToriBridge_SingleInstance_v2";
    /// <summary>Signalled by a second launch so the running instance brings its window to the front.</summary>
    public const string ShowEventName = @"Global\iToriBridge_ShowWindow_v2";
    /// <summary>The v1.x mutex is also held so an old v1.0.3 exe refuses to start while v2.0 runs.</summary>
    private const string LegacyMutexName = @"Local\iToriBridge.single";

    private Mutex? _single;
    private Mutex? _legacy;
    private bool _legacyRunning;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    public static AppSettings Settings { get; private set; } = new();
    public static ApiClient Api { get; private set; } = null!;
    public static TokenStore.Session? Session { get; set; }
    /// <summary>Account quota from login / me / bridge sync.</summary>
    public static int MaxDevices { get; set; } = 1;
    public static string Plan { get; set; } = "trial";
    public static string? UserId { get; set; }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    private const int ASFW_ANY = -1;

    /// <summary>True when this process owns the instance; false = another copy runs (it was asked to show itself).</summary>
    private bool AcquireSingleInstance()
    {
        bool created;
        try { _single = new Mutex(true, MutexName, out created); }
        catch (UnauthorizedAccessException) { created = false; } // exists, owned by another user session
        catch (WaitHandleCannotBeOpenedException) { created = false; }
        if (created)
        {
            try { _legacy = new Mutex(true, LegacyMutexName, out bool legacyFirst); if (!legacyFirst) { _legacy.Dispose(); _legacy = null; ReleaseSingle(); _legacyRunning = true; return false; } }
            catch { }
            return true;
        }
        // An abandoned mutex (crashed instance) is acquirable: WaitOne throws AbandonedMutexException but we then own it.
        if (_single != null)
        {
            try { if (_single.WaitOne(0)) return AcquireLegacyOrQuit(); }
            catch (AbandonedMutexException) { return AcquireLegacyOrQuit(); }
            catch { }
            _single.Dispose();
            _single = null;
        }
        SignalOther();
        return false;
    }

    private bool AcquireLegacyOrQuit()
    {
        try { _legacy = new Mutex(true, LegacyMutexName, out bool legacyFirst); if (!legacyFirst) { _legacy.Dispose(); _legacy = null; ReleaseSingle(); _legacyRunning = true; return false; } }
        catch { }
        return true;
    }

    private void ReleaseSingle()
    {
        try { _single?.ReleaseMutex(); } catch { }
        _single?.Dispose();
        _single = null;
    }

    private static void SignalOther()
    {
        try { AllowSetForegroundWindow(ASFW_ANY); } catch { }
        try
        {
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out var ev)) using (ev) ev.Set();
        }
        catch { }
    }

    private void ListenForShowRequests()
    {
        try
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out _);
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) =>
                Dispatcher.BeginInvoke(() =>
                {
                    foreach (Window w in Windows)
                    {
                        if (w is MainWindow mw) { mw.ShowFromOutside(); return; }
                        if (w is LoginWindow lw) { lw.Show(); lw.WindowState = WindowState.Normal; lw.Activate(); return; }
                    }
                }), null, Timeout.Infinite, false);
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!AcquireSingleInstance())
        {
            if (_legacyRunning)
                MessageBox.Show("이전 버전(iToriBridge v1.x)이 실행 중입니다. 트레이에서 이전 버전을 종료한 뒤 다시 실행해 주세요.", "iToriBridge", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        ListenForShowRequests();
        Settings = AppSettings.Load();
        Loc.I.Language = Settings.Language ?? Loc.Detect();
        Api = new ApiClient(string.IsNullOrWhiteSpace(Settings.ServerUrl) ? BridgeDefaults.ServerUrl : Settings.ServerUrl!);
        Session = TokenStore.Load();
        // A normal launch (double-click) always opens the full main window.
        // Hidden to the tray only when launched by Windows auto-start ("--tray") or explicitly with "--minimized".
        bool tray = e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (Session == null) ShowLogin();
        else ShowMain(tray);
    }

    public static void ShowLogin()
    {
        var w = new LoginWindow();
        w.Show();
    }

    public static void ShowMain(bool startHidden)
    {
        var w = new MainWindow();
        if (startHidden) w.StartInTray();
        else { w.Show(); w.WindowState = WindowState.Normal; w.Activate(); }
    }

    public static void SignOut()
    {
        TokenStore.Clear();
        Session = null;
        UserId = null;
        MaxDevices = 1;
        Plan = "trial";
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _showWait?.Unregister(null); } catch { }
        _showEvent?.Dispose();
        try { _legacy?.ReleaseMutex(); } catch { }
        _legacy?.Dispose();
        ReleaseSingle();
        base.OnExit(e);
    }
}
