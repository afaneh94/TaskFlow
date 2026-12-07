using System.Security.Cryptography;
using System.Text;

namespace TaskFlow.Application.Features.Auth;

/// <summary>Opaque refresh tokens: 256 bits from a CSPRNG, stored only as a SHA-256 hash.</summary>
/// <remarks>
/// A fast hash (not BCrypt) is appropriate here: the input is high-entropy random data, not a guessable password,
/// and lookups must be by hash.
/// </remarks>
public static class RefreshTokenCrypto
{
    public static string Generate() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
