using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace DevPlan.Api.Auth;

/// <summary>
/// Одноразовые коды по времени (TOTP, RFC 6238): HMAC-SHA1, 6 цифр, шаг 30 секунд — как в Яндекс Ключе
/// и Google Authenticator. Окно — текущий шаг ±1.
/// </summary>
internal static class Totp
{
    public const int Digits = 6;

    public const int StepSeconds = 30;

    public const int AllowedStepDrift = 1;

    public static long TimeStep(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    public static string Code(byte[] key, long timeStep)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, timeStep);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
#pragma warning disable CA5350 // SHA1 в TOTP — требование RFC 6238 и приложений-аутентификаторов, не хеш для хранения.
        HMACSHA1.HashData(key, counter, hash);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0f;
        var binary = BinaryPrimitives.ReadInt32BigEndian(hash.Slice(offset, 4)) & 0x7fffffff;
        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Шаг времени, которому соответствует код, если код верен и этот шаг позже <paramref name="lastUsedStep"/>
    /// (повторно тот же код не принимается); иначе <c>null</c>.
    /// </summary>
    public static long? Match(byte[] key, string code, DateTimeOffset now, long? lastUsedStep)
    {
        if (code.Length != Digits || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var current = TimeStep(now);
        for (var step = current - AllowedStepDrift; step <= current + AllowedStepDrift; step++)
        {
            if (step > (lastUsedStep ?? long.MinValue) &&
                CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.ASCII.GetBytes(Code(key, step)),
                    System.Text.Encoding.ASCII.GetBytes(code)))
            {
                return step;
            }
        }

        return null;
    }

    /// <summary>Ключ из Base32 (RFC 4648, без учёта регистра, пробелов и <c>=</c>); <c>null</c> — недопустимые символы.</summary>
    public static byte[]? FromBase32(string text)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(text.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var raw in text)
        {
            if (raw is ' ' or '=' or '-')
            {
                continue;
            }

            var index = alphabet.IndexOf(char.ToUpperInvariant(raw), StringComparison.Ordinal);
            if (index < 0)
            {
                return null;
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)(buffer >> bits));
                buffer &= (1 << bits) - 1;
            }
        }

        return bytes.ToArray();
    }
}
