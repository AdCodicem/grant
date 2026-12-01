using System.Text.Json;
using System.Text.Json.Serialization;

namespace Grant.SharedKernel.Serialization;

/// <summary>
/// Enums as they cross the wire: the names their <see cref="JsonStringEnumMemberNameAttribute"/>
/// give (<c>non-production</c>), never their numbers. Query strings bind enums by their C# name
/// and accept numbers; this reads them as JSON bodies do.
/// </summary>
public static class WireNames
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { Converter() } };

    /// <summary>The converter every JSON body uses: names only, no integers.</summary>
    public static JsonStringEnumConverter Converter() => new(namingPolicy: null, allowIntegerValues: false);

    /// <summary>Reads <paramref name="value"/> as its wire name.</summary>
    public static bool TryParse<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        result = default;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        try
        {
            result = JsonSerializer.Deserialize<TEnum>(JsonSerializer.Serialize(value), Options);
            return Enum.IsDefined(result);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
