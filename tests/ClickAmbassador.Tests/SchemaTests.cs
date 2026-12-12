using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClickAmbassador.Tests;

/// <summary>
/// Every response and request-body type against an example built from its schema (Fixtures/examples.json, written by
/// scripts/generate.py), with every property and with only the required ones: it must parse, and writing it back must
/// give the same JSON.
/// </summary>
public class SchemaTests
{
    internal static readonly JsonNode Examples = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "examples.json")))!;

    [Theory]
    [InlineData("full")]
    [InlineData("minimal")]
    public void EverySchemaRoundTrips(string variant)
    {
        var failures = new List<string>();
        foreach (var (kind, id, type) in SchemaCases.All)
        {
            var example = Examples[variant]![kind]![id]!;
            try
            {
                var info = ClickAmbassadorJson.Options.GetTypeInfo(type);
                var parsed = JsonSerializer.Deserialize(example.ToJsonString(), info);
                var written = JsonNode.Parse(JsonSerializer.Serialize(parsed, info));
                if (!JsonNode.DeepEquals(written, example))
                {
                    failures.Add($"{kind} of {id} does not round-trip:\n  wrote {written?.ToJsonString()}\n  from  {example.ToJsonString()}");
                }
            }
            catch (Exception e)
            {
                failures.Add($"{kind} of {id}: {e.Message}");
            }
        }

        Assert.True(failures.Count == 0, $"{failures.Count} failures\n" + string.Join("\n", failures.Take(10)));
    }
}
