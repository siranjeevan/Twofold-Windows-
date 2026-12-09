using Microsoft.Extensions.DependencyInjection;
using Twofold.Core.Utilities;
using Twofold.Infrastructure.Platform;
using Twofold.Infrastructure.Security;
using Twofold.Infrastructure.Storage;

namespace Twofold.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddTwofoldInfrastructure(
        this IServiceCollection services,
        string? baseDirectory = null)
    {
        services.AddSingleton<ITimeProvider>(SystemTimeProvider.Instance);
        services.AddSingleton<ISecretStore>(_ => new DpapiSecretStore(baseDirectory));
        services.AddSingleton(_ => new SqliteAccountRepository(baseDirectory));
        services.AddSingleton<AccountService>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<IWindowsHelloService, WindowsHelloService>();
        services.AddSingleton<IQrImageDecoder, QrImageDecoder>();
        services.AddSingleton<IClipboardBackend, WindowsClipboardBackend>();
        services.AddSingleton<ClipboardService>();
        services.AddSingleton<IStartupService, StartupService>();
        return services;
    }
}
