using System.Text.Json;
using DegenHub.Core;

namespace DegenHub.Infrastructure;

/// <summary>Portable view choices only; no display coordinates or preferences.</summary>
public static class WorkspaceBackupFormat
{
    public const int MaximumBytes = 2048;
    public static byte[] Export(WorkspaceState state)
    {
        state.Validate();
        return JsonSerializer.SerializeToUtf8Bytes(new { format = "degenhub-workspace", version = 1, page = state.Page, filter = state.Filter, sort = state.Sort });
    }

    public static WorkspaceState Import(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Workspace backup exceeds 2048 bytes.");
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 2 });
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a workspace object.");
            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var entry in json.RootElement.EnumerateObject())
                if (entry.Name is not ("format" or "version" or "page" or "filter" or "sort") || !fields.TryAdd(entry.Name, entry.Value))
                    throw new InvalidDataException("Unexpected or duplicate workspace field.");
            string Read(string name) => fields.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()! : throw new InvalidDataException("A workspace field is missing or invalid.");
            if (fields.Count != 5 || Read("format") != "degenhub-workspace" ||
                fields["version"].ValueKind != JsonValueKind.Number || !fields["version"].TryGetInt32(out var version) || version != 1)
                throw new InvalidDataException("Unsupported workspace backup format.");
            return new WorkspaceState { Page = Read("page"), Filter = Read("filter"), Sort = Read("sort") }.Validate();
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid workspace backup JSON.", ex); }
    }
}
