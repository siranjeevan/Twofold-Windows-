using Windows.Security.Credentials.UI;

namespace Twofold.Infrastructure.Security;

public enum WindowsHelloAvailability
{
    Available,
    NotConfigured,
    DeviceNotPresent,
    DisabledByPolicy,
    NotAvailable
}

public enum WindowsHelloVerificationResult
{
    Verified,
    Canceled,
    Failed,
    Unavailable
}

public interface IWindowsHelloService
{
    Task<WindowsHelloAvailability> CheckAvailabilityAsync();
    Task<WindowsHelloVerificationResult> VerifyAsync(string message);
}

/// <summary>
/// Integrates with Windows Hello via <see cref="UserConsentVerifier"/> for optional app unlock.
/// </summary>
public sealed class WindowsHelloService : IWindowsHelloService
{
    public async Task<WindowsHelloAvailability> CheckAvailabilityAsync()
    {
        try
        {
            var status = await UserConsentVerifier.CheckAvailabilityAsync();
            return status switch
            {
                UserConsentVerifierAvailability.Available => WindowsHelloAvailability.Available,
                UserConsentVerifierAvailability.DeviceNotPresent => WindowsHelloAvailability.DeviceNotPresent,
                UserConsentVerifierAvailability.NotConfiguredForUser => WindowsHelloAvailability.NotConfigured,
                UserConsentVerifierAvailability.DisabledByPolicy => WindowsHelloAvailability.DisabledByPolicy,
                _ => WindowsHelloAvailability.NotAvailable
            };
        }
        catch
        {
            return WindowsHelloAvailability.NotAvailable;
        }
    }

    public async Task<WindowsHelloVerificationResult> VerifyAsync(string message)
    {
        try
        {
            var availability = await CheckAvailabilityAsync();
            if (availability != WindowsHelloAvailability.Available)
                return WindowsHelloVerificationResult.Unavailable;

            var result = await UserConsentVerifier.RequestVerificationAsync(message);
            return result switch
            {
                UserConsentVerificationResult.Verified => WindowsHelloVerificationResult.Verified,
                UserConsentVerificationResult.Canceled => WindowsHelloVerificationResult.Canceled,
                UserConsentVerificationResult.DeviceNotPresent or
                UserConsentVerificationResult.NotConfiguredForUser or
                UserConsentVerificationResult.DisabledByPolicy => WindowsHelloVerificationResult.Unavailable,
                _ => WindowsHelloVerificationResult.Failed
            };
        }
        catch
        {
            return WindowsHelloVerificationResult.Failed;
        }
    }
}
