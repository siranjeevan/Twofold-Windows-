using System.Text;

namespace Twofold.Core.OTP;

/// <summary>
/// RFC 4648 compatible Base32 encoder and decoder.
/// Handles valid padding, case normalization, spaces, and dashes while rejecting malformed input.
/// </summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private static readonly sbyte[] DecodeTable = CreateDecodeTable();

    private static sbyte[] CreateDecodeTable()
    {
        var table = new sbyte[128];
        Array.Fill(table, (sbyte)-1);
        for (int i = 0; i < Alphabet.Length; i++)
        {
            table[Alphabet[i]] = (sbyte)i;
            table[char.ToLowerInvariant(Alphabet[i])] = (sbyte)i;
        }
        return table;
    }

    /// <summary>
    /// Attempts to decode a Base32-encoded string into raw bytes.
    /// Tolerates spaces, dashes, newlines, lowercase characters, and optional RFC 4648 padding.
    /// </summary>
    public static bool TryDecode(string? input, out byte[] bytes)
    {
        bytes = [];
        if (input is null)
            return false;

        // Strip common formatting separators (spaces, dashes, tabs, newlines)
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c is ' ' or '-' or '\t' or '\r' or '\n')
                continue;
            sb.Append(c);
        }

        if (sb.Length == 0)
        {
            bytes = [];
            return true;
        }

        string cleaned = sb.ToString();

        // Validate padding: '=' may only appear at the end
        int firstPad = cleaned.IndexOf('=');
        int dataLength = cleaned.Length;
        if (firstPad >= 0)
        {
            if (cleaned.Length % 8 != 0)
                return false;

            for (int i = firstPad; i < cleaned.Length; i++)
            {
                if (cleaned[i] != '=')
                    return false;
            }

            int padCount = cleaned.Length - firstPad;
            if (padCount is not (1 or 3 or 4 or 6))
                return false;

            dataLength = firstPad;
        }

        // Unpadded data length mod 8 cannot be 1, 3, or 6 per RFC 4648
        if (dataLength == 0)
            return false;

        int mod = dataLength % 8;
        if (mod is 1 or 3 or 6)
            return false;

        int outputLength = (dataLength * 5) / 8;
        var result = new byte[outputLength];

        ulong buffer = 0;
        int bitsInBuffer = 0;
        int outIndex = 0;

        for (int i = 0; i < dataLength; i++)
        {
            char c = cleaned[i];
            if (c >= 128)
                return false;

            sbyte val = DecodeTable[c];
            if (val < 0)
                return false;

            buffer = (buffer << 5) | (byte)val;
            bitsInBuffer += 5;

            if (bitsInBuffer >= 8)
            {
                bitsInBuffer -= 8;
                result[outIndex++] = (byte)((buffer >> bitsInBuffer) & 0xFF);
            }
        }

        bytes = result;
        return true;
    }

    /// <summary>
    /// Decodes a Base32-encoded string into raw bytes, or returns null if invalid.
    /// </summary>
    public static byte[]? Decode(string? input) =>
        TryDecode(input, out var bytes) ? bytes : null;

    /// <summary>
    /// Decodes a Base32-encoded OTP secret, requiring at least 1 byte of decoded key material.
    /// </summary>
    public static bool TryDecodeNonEmpty(string? input, out byte[] bytes)
    {
        if (!TryDecode(input, out bytes) || bytes.Length == 0)
        {
            bytes = [];
            return false;
        }
        return true;
    }

    /// <summary>
    /// Encodes raw bytes to an RFC 4648 uppercase Base32 string with '=' padding.
    /// </summary>
    public static string Encode(ReadOnlySpan<byte> data, bool includePadding = true)
    {
        if (data.IsEmpty)
            return string.Empty;

        int estimatedChars = ((data.Length + 4) / 5) * 8;
        var sb = new StringBuilder(estimatedChars);

        uint buffer = 0;
        int bitsInBuffer = 0;

        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bitsInBuffer += 8;

            while (bitsInBuffer >= 5)
            {
                bitsInBuffer -= 5;
                int index = (int)((buffer >> bitsInBuffer) & 0x1F);
                sb.Append(Alphabet[index]);
            }
        }

        if (bitsInBuffer > 0)
        {
            int index = (int)((buffer << (5 - bitsInBuffer)) & 0x1F);
            sb.Append(Alphabet[index]);
        }

        if (includePadding)
        {
            int padCount = (8 - (sb.Length % 8)) % 8;
            if (padCount > 0)
                sb.Append('=', padCount);
        }

        return sb.ToString();
    }
}
