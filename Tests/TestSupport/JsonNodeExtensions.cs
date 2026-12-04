using System;
using System.Linq;
using System.Text.Json.Nodes;

namespace Tasks.GraphQL.Tests.TestSupport;

public static class JsonNodeExtensions
{
    /// <summary>
    /// Nawigacja po JSON-ie ścieżką rozdzielaną "/" (nazwy pól ES zawierają kropki).
    /// Np. "query/bool/filter/0/terms/participants.keyword". Zwraca null, gdy czegoś brak.
    /// </summary>
    public static JsonNode? At(this JsonNode? node, string path)
    {
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            node = node switch
            {
                JsonArray array when int.TryParse(segment, out var index) =>
                    index < array.Count ? array[index] : null,
                JsonObject obj => obj[segment],
                _ => null
            };
        }

        return node;
    }

    /// <summary>Pierwszy (w głąb) obiekt JSON, który ma pole o podanej nazwie — niezależnie od zagnieżdżenia.</summary>
    public static JsonNode? FindProperty(this JsonNode? node, string name) => node switch
    {
        JsonObject obj when obj.ContainsKey(name) => obj[name],
        JsonObject obj => obj.Select(p => p.Value.FindProperty(name)).FirstOrDefault(n => n is not null),
        JsonArray array => array.Select(n => n.FindProperty(name)).FirstOrDefault(n => n is not null),
        _ => null
    };
}
