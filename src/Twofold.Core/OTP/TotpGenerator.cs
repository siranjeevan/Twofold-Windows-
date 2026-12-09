using Twofold.Core.Models;

namespace Twofold.Core.OTP;

/// <summary>
/// RFC 6238 Time-Based One-Time Password (TOTP) generator.
/// </summary>
public static class TotpGenerator
{
    /// <summary>
    /// Generates a TOTP code for the specified UTC timestamp.
    /// </summary>
    public static string? Generate(
        ReadOnlySpan<byte> secret,
        DateTimeOffset timestamp,
        OTPAlgorithm algorithm = OTPAlgorithm.Sha1,
        int digits = 6,
        int period = 30)
    {
        if (period <= 0)
            return null;

        long unixSeconds = timestamp.ToUnixTimeSeconds();
        if (unixSeconds < 0)
            return null;

        ulong counter = (ulong)(unixSeconds / period);
        return HotpGenerator.Generate(secret, counter, algorithm, digits);
    }

    /// <summary>
    /// Returns the integer number of seconds remaining in the current TOTP period (1..period).
    /// </summary>
    public static int GetRemainingSeconds(DateTimeOffset timestamp, int period)
    {
        if (period <= 0)
            return 0;

        long unixSeconds = timestamp.ToUnixTimeSeconds();
        int elapsed = (int)(((unixSeconds % period) + period) % period);
        return period - elapsed;
    }

    /// <summary>
    /// Returns the fractional remaining time in seconds for smooth progress ring animation.
    /// </summary>
    public static double GetRemainingSecondsPrecise(DateTimeOffset timestamp, int period)
    {
        if (period <= 0)
            return 0;

        double totalSeconds = timestamp.ToUnixTimeMilliseconds() / 1000.0;
        double elapsed = ((totalSeconds % period) + period) % period;
        return period - elapsed;
    }

    /// <summary>
    /// Returns the normalized remaining progress (0.0 to 1.0) in the current TOTP window.
    /// </summary>
    public static double GetProgress(DateTimeOffset timestamp, int period)
    {
        if (period <= 0)
            return 0;

        return Math.Clamp(GetRemainingSecondsPrecise(timestamp, period) / period, 0.0, 1.0);
    }
}
