using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Tasks.GraphQL.Tests.TestSupport;

public static class JTokenParser
{
    /// <summary>
    /// Parsowanie bez zamiany stringów na DateTime (domyślne zachowanie JToken.Parse),
    /// żeby daty w zapytaniach ES dało się porównywać jako tekst.
    /// </summary>
    public static JToken Parse(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        return JToken.Load(reader);
    }
}

public static class JTokenExtensions
{
    /// <summary>
    /// Nawigacja po JSON-ie ścieżką rozdzielaną "/" (nazwy pól ES zawierają kropki,
    /// więc SelectToken z kropkami się nie nadaje). Np. "query/bool/filter/0/terms/participants.keyword".
    /// Zwraca null, gdy czegoś brak.
    /// </summary>
    public static JToken? At(this JToken? token, string path)
    {
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            token = token switch
            {
                JArray array when int.TryParse(segment, out var index) =>
                    index < array.Count ? array[index] : null,
                JObject obj => obj[segment],
                _ => null
            };
        }

        return token;
    }

    /// <summary>Pierwsze (w głąb) pole o podanej nazwie — niezależnie od zagnieżdżenia.</summary>
    public static JToken? FindProperty(this JToken? token, string name) => token switch
    {
        JObject obj when obj.ContainsKey(name) => obj[name],
        JObject obj => obj.Properties().Select(p => p.Value.FindProperty(name)).FirstOrDefault(t => t is not null),
        JArray array => array.Select(t => t.FindProperty(name)).FirstOrDefault(t => t is not null),
        _ => null
    };
}
