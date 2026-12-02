using System.Text.Json;
using System.Text.Json.Serialization;

namespace DegenHub.Infrastructure;

public static class StrictJson
{
    public static readonly JsonSerializerOptions Options = new() {
        PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 8
    };
    public static T Read<T>(ReadOnlySpan<byte> bytes, int maximum)
    {
        if (bytes.Length == 0 || bytes.Length > maximum) throw new InvalidDataException("Metadata size is invalid.");
        try
        {
            using var document = JsonDocument.Parse(bytes.ToArray(), new() { MaxDepth = 8 });
            CheckDuplicates(document.RootElement);
            return JsonSerializer.Deserialize<T>(bytes, Options) ?? throw new InvalidDataException("Empty metadata.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Metadata format is invalid.", ex); }
    }
    private static void CheckDuplicates(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in value.EnumerateObject())
            {
                if (!names.Add(item.Name)) throw new InvalidDataException("Duplicate metadata field.");
                CheckDuplicates(item.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) CheckDuplicates(item);
    }
}
