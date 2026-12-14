using System.Text;
using System.Text.Json;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

public static class FamilyPaletteFormat
{
    public const int MaximumBytes = 4096;
    public static byte[] Export(string accent)
    {
        if (!AppearanceCatalog.ValidHex(accent)) throw new InvalidDataException("A palette accent must be # followed by six ASCII hex digits.");
        return Encoding.UTF8.GetBytes("{\"format\":\"family-palette\",\"version\":1,\"accent\":\"" + accent.ToUpperInvariant() + "\"}");
    }
    public static string Import(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumBytes) throw new InvalidDataException("A palette must be a JSON document no larger than 4 KB.");
        // UTF-8 BOM is common for local JSON files, but counts towards the size limit.
        if (bytes.Span.StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) bytes = bytes[3..];
        try
        {
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A palette must be a JSON object.");
            StrictJson.RejectDuplicateFields(root);
            if (root.EnumerateObject().Count() != 3 ||
                !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || format.GetString() != "family-palette" ||
                !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int i) || i != 1 ||
                !root.TryGetProperty("accent", out var color) || color.ValueKind != JsonValueKind.String ||
                color.GetString() is not { } accent || !AppearanceCatalog.ValidHex(accent))
                throw new InvalidDataException("Only family-palette version 1 with a #RRGGBB accent is supported.");
            return accent.ToUpperInvariant();
        }
        catch (JsonException ex) { throw new InvalidDataException("The palette JSON is invalid.", ex); }
    }
}
