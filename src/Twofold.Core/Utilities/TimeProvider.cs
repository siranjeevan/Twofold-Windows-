namespace Twofold.Core.Utilities;

/// <summary>
/// Abstraction for current UTC time to enable deterministic testing of TOTP generation.
/// </summary>
public interface ITimeProvider
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>
/// Default system wall-clock time provider.
/// </summary>
public sealed class SystemTimeProvider : ITimeProvider
{
    public static SystemTimeProvider Instance { get; } = new();

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
