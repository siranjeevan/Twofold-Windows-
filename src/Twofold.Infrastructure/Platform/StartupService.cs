using Microsoft.Win32;
using Windows.ApplicationModel;

namespace Twofold.Infrastructure.Platform;

public interface IStartupService
{
    Task<bool> IsEnabledAsync();
    Task<bool> SetEnabledAsync(bool enabled);
}

/// <summary>
/// Manages Launch at Login for both MSIX-packaged (<see cref="StartupTask"/>) and
/// unpackaged (<c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>) deployments.
/// </summary>
public sealed class StartupService : IStartupService
{
    private const string StartupTaskId = "TwofoldStartupTask";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "Twofold";

    public static bool IsPackagedApp()
    {
        try
        {
            _ = Package.Current;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> IsEnabledAsync()
    {
        if (IsPackagedApp())
        {
            try
            {
                var task = await StartupTask.GetAsync(StartupTaskId);
                return task.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            }
            catch
            {
                return false;
            }
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(AppValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> SetEnabledAsync(bool enabled)
    {
        if (IsPackagedApp())
        {
            try
            {
                var task = await StartupTask.GetAsync(StartupTaskId);
                if (enabled)
                {
                    var state = await task.RequestEnableAsync();
                    return state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
                }
                else
                {
                    task.Disable();
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key is null)
                return false;

            if (enabled)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    return false;

                key.SetValue(AppValueName, $"\"{exePath}\" --minimized");
                return true;
            }
            else
            {
                key.DeleteValue(AppValueName, throwOnMissingValue: false);
                return false;
            }
        }
        catch
        {
            return false;
        }
    }
}
