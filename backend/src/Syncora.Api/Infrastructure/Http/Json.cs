using System.Text.Json;
using System.Text.Json.Serialization;

namespace Syncora.Api.Infrastructure.Http;

public static class Json
{
    public static readonly JsonSerializerOptions Options = Create();

    public static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
}

/// <summary>Helpers for PATCH bodies where "absent" and "null" mean different things.</summary>
public static class Patch
{
    public static bool Has(JsonElement body, string name, out JsonElement value)
    {
        value = default;
        return body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out value);
    }

    public static string? String(JsonElement v, string field, Dictionary<string, string[]> errors)
    {
        if (v.ValueKind == JsonValueKind.Null) return null;
        if (v.ValueKind != JsonValueKind.String) { errors[field] = ["Deve ser texto."]; return null; }
        return v.GetString();
    }

    public static long? Long(JsonElement body, string name)
    {
        if (!Has(body, name, out var v) || v.ValueKind != JsonValueKind.Number) return null;
        return v.TryGetInt64(out var l) ? l : null;
    }
}
