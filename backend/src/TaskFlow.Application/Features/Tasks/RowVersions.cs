namespace TaskFlow.Application.Features.Tasks;

/// <summary>Rowversions travel to clients as base64 strings.</summary>
internal static class RowVersions
{
    public static string Encode(byte[]? value) => value is { Length: > 0 } ? Convert.ToBase64String(value) : string.Empty;

    public static bool IsValid(string? value) => TryDecode(value, out _);

    public static bool TryDecode(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(value) || value.Length > 24)
        {
            return false;
        }

        var buffer = new byte[16];
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written == 0)
        {
            return false;
        }

        bytes = buffer[..written];
        return true;
    }
}
