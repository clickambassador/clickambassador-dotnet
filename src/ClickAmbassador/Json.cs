using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ClickAmbassador;

/// <summary>How this package reads and writes JSON. Use <see cref="Options"/> to serialize the model types yourself.</summary>
public static class ClickAmbassadorJson
{
    /// <summary>Source-generated metadata for every model, UTC timestamps, and explicit nulls where a request field can be cleared.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = ClickAmbassadorJsonContext.Default.WithAddedModifier(ExplicitNulls),
        };
        options.Converters.Add(new UtcTimestampConverter());
        options.MakeReadOnly();
        return options;
    }

    internal static T Read<T>(byte[] json)
    {
        try
        {
            // Null only for a literal `null` body, which T (a nullable data type) allows.
            return JsonSerializer.Deserialize(json, (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T)))!;
        }
        catch (JsonException e)
        {
            throw new ApiResponseException($"Could not read the response: {e.Message}", e);
        }
    }

    internal static byte[] Write(object value) => JsonSerializer.SerializeToUtf8Bytes(value, Options.GetTypeInfo(value.GetType()));

    /// <summary>In request types that can clear a field, null is written only where it was assigned (or is required).</summary>
    private static void ExplicitNulls(JsonTypeInfo info)
    {
        if (!typeof(IExplicitNulls).IsAssignableFrom(info.Type))
        {
            return;
        }

        foreach (var property in info.Properties)
        {
            var name = property.Name;
            property.ShouldSerialize = (owner, value) => value is not null || ((IExplicitNulls)owner).IsSet(name);
        }
    }

    private sealed class UtcTimestampConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetDateTimeOffset();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
    }
}

/// <summary>A request type that tells an assigned null (clear the value) from an unset property (leave it alone).</summary>
public interface IExplicitNulls
{
    /// <summary>Whether the property with this JSON name must be written even when it is null.</summary>
    bool IsSet(string jsonName);
}

/// <summary>The <c>{ "data": ... }</c> wrapper of single answers. The typed methods return the data itself.</summary>
public sealed record DataEnvelope<T>
{
    /// <summary>The answer.</summary>
    [JsonPropertyName("data")]
    public T Data { get; init; } = default!;
}

internal static class QueryString
{
    public static void Add(List<KeyValuePair<string, string>> query, string name, string? value)
    {
        if (value is not null)
        {
            query.Add(new(name, value));
        }
    }

    public static void Add(List<KeyValuePair<string, string>> query, string name, long? value)
    {
        if (value is { } v)
        {
            query.Add(new(name, v.ToString(CultureInfo.InvariantCulture)));
        }
    }

    public static void Add(List<KeyValuePair<string, string>> query, string name, bool? value)
    {
        if (value is { } v)
        {
            query.Add(new(name, v ? "true" : "false"));
        }
    }

    public static string Build(List<KeyValuePair<string, string>>? query, bool dryRun)
    {
        var pairs = (query ?? []).Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value));
        var text = string.Join("&", dryRun ? pairs.Append("dry_run=true") : pairs);
        return text.Length == 0 ? text : "?" + text;
    }
}
