namespace Twofold.Infrastructure.Storage;

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public sealed record AppSettings
{
    public AppThemeMode Theme { get; init; } = AppThemeMode.System;
    public int ClipboardClearSeconds { get; init; } = 30; // 0 = disabled
    public bool MinimizeToTray { get; init; } = true;
    public bool RequireWindowsHello { get; init; } = false;
    public bool StartAtLogin { get; init; } = true;
}

public sealed class SettingsService
{
    private const string ThemeKey = "Theme";
    private const string ClipboardClearKey = "ClipboardClearSeconds";
    private const string MinimizeToTrayKey = "MinimizeToTray";
    private const string RequireHelloKey = "RequireWindowsHello";
    private const string StartAtLoginKey = "StartAtLogin";

    private readonly SqliteAccountRepository _repository;

    public SettingsService(SqliteAccountRepository repository)
    {
        _repository = repository;
    }

    public async Task<AppSettings> LoadAsync(CancellationToken ct = default)
    {
        var themeStr = await _repository.GetSettingAsync(ThemeKey, ct);
        var clipStr = await _repository.GetSettingAsync(ClipboardClearKey, ct);
        var trayStr = await _repository.GetSettingAsync(MinimizeToTrayKey, ct);
        var helloStr = await _repository.GetSettingAsync(RequireHelloKey, ct);
        var startupStr = await _repository.GetSettingAsync(StartAtLoginKey, ct);

        return new AppSettings
        {
            Theme = Enum.TryParse<AppThemeMode>(themeStr, out var t) ? t : AppThemeMode.System,
            ClipboardClearSeconds = int.TryParse(clipStr, out int c) && c >= 0 ? c : 30,
            MinimizeToTray = !bool.TryParse(trayStr, out bool m) || m,
            RequireWindowsHello = bool.TryParse(helloStr, out bool h) && h,
            StartAtLogin = !bool.TryParse(startupStr, out bool s) || s
        };
    }

    public async Task<bool> HasStartAtLoginPreferenceAsync(CancellationToken ct = default) =>
        await _repository.GetSettingAsync(StartAtLoginKey, ct) is not null;

    public async Task SaveAsync(AppSettings settings, CancellationToken ct = default)
    {
        await _repository.SetSettingAsync(ThemeKey, settings.Theme.ToString(), ct);
        await _repository.SetSettingAsync(ClipboardClearKey, settings.ClipboardClearSeconds.ToString(), ct);
        await _repository.SetSettingAsync(MinimizeToTrayKey, settings.MinimizeToTray.ToString(), ct);
        await _repository.SetSettingAsync(RequireHelloKey, settings.RequireWindowsHello.ToString(), ct);
        await _repository.SetSettingAsync(StartAtLoginKey, settings.StartAtLogin.ToString(), ct);
    }
}
