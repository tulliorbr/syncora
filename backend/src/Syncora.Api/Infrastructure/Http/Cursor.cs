using System.Buffers.Text;
using System.Text;

namespace Syncora.Api.Infrastructure.Http;

/// <summary>Opaque keyset cursor: "ticks|guid" encoded as base64url (FR-X-003).</summary>
public static class Cursor
{
    public static string Encode(DateTimeOffset at, Guid id) =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{at.UtcTicks}|{id}"));

    public static (DateTimeOffset At, Guid Id)? Decode(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return null;
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor)).Split('|');
            return (new DateTimeOffset(long.Parse(parts[0]), TimeSpan.Zero), Guid.Parse(parts[1]));
        }
        catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentException)
        {
            throw ApiProblem.BadRequest("INVALID_CURSOR", "Cursor inválido.");
        }
    }

    public static int Limit(int? limit, int @default = 25) => Math.Clamp(limit ?? @default, 1, 100);
}

public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);
