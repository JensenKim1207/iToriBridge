using Microsoft.Win32;

namespace IToriBridge.Core;

/// <summary>Start with Windows through HKCU\Software\Microsoft\Windows\CurrentVersion\Run (no admin rights).</summary>
public static class AutoStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "iToriBridge";

    /// <summary>StartupTask TaskId declared in the MSIX manifest (desktop:StartupTask).</summary>
    public const string StoreStartupTaskId = "iToriBridgeStartup";

    /// <summary>
    /// True when "Start with Windows" can be changed from inside the app.
    /// Standalone .exe: always. Store build: only when compiled with the Windows SDK projections (STORE_BUILD).
    /// </summary>
    public static bool CanToggleInApp =>
#if STORE_BUILD
        true;
#else
        !StoreBuild.IsStore;
#endif

    public static void Apply(bool enabled)
    {
        // Packaged (Store/MSIX) apps live under C:\Program Files\WindowsApps and must use the manifest StartupTask,
        // so never write the HKCU Run value for them.
        if (StoreBuild.IsStore) return;
        using var k = Registry.CurrentUser.OpenSubKey(Key, true) ?? Registry.CurrentUser.CreateSubKey(Key);
        if (enabled && Environment.ProcessPath is string exe) k.SetValue(Name, "\"" + exe + "\" --tray");
        else k.DeleteValue(Name, false);
    }

    /// <summary>
    /// Store build: turn the MSIX StartupTask on/off and return the resulting enabled state
    /// (false if the user or policy disabled it in Windows Settings). Standalone .exe: HKCU Run, returns <paramref name="enabled"/>.
    /// </summary>
    public static async System.Threading.Tasks.Task<bool> ApplyAsync(bool enabled)
    {
        if (!StoreBuild.IsStore)
        {
            Apply(enabled);
            return await System.Threading.Tasks.Task.FromResult(enabled);
        }
#if STORE_BUILD
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(StoreStartupTaskId);
            if (enabled)
            {
                if (task.State == Windows.ApplicationModel.StartupTaskState.Disabled)
                    await task.RequestEnableAsync();
            }
            else if (task.State == Windows.ApplicationModel.StartupTaskState.Enabled)
            {
                task.Disable();
            }
            task = await Windows.ApplicationModel.StartupTask.GetAsync(StoreStartupTaskId);
            return task.State == Windows.ApplicationModel.StartupTaskState.Enabled
                || task.State == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }
        catch { return false; }
#else
        return false;
#endif
    }

    /// <summary>Store build: current StartupTask state (null when not a Store build or unavailable).</summary>
    public static async System.Threading.Tasks.Task<bool?> GetStoreEnabledAsync()
    {
#if STORE_BUILD
        if (!StoreBuild.IsStore) return null;
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(StoreStartupTaskId);
            return task.State == Windows.ApplicationModel.StartupTaskState.Enabled
                || task.State == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
        }
        catch { return null; }
#else
        await System.Threading.Tasks.Task.CompletedTask;
        return null;
#endif
    }
}
