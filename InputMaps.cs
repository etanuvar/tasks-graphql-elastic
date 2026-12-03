using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Tasks.GraphQL.Elastic;

/// <summary>
/// IFilterContext.ToDictionary() / ISortingContext.ToList() zwracają drzewo słowników i list.
/// Dokładne typy kolekcji różnią się między wersjami HC, więc normalizujemy je tutaj.
/// </summary>
internal static class InputMaps
{
    public static bool TryAsMap(object? value, out IReadOnlyDictionary<string, object?> map)
    {
        switch (value)
        {
            case IReadOnlyDictionary<string, object?> ro:
                map = ro;
                return true;
            case IDictionary<string, object?> d:
                map = d.ToDictionary(kv => kv.Key, kv => kv.Value);
                return true;
            case IDictionary nd:
                map = nd.Keys.Cast<object>().ToDictionary(k => k.ToString()!, k => nd[k]);
                return true;
            case IEnumerable<KeyValuePair<string, object?>> kvs:
                map = kvs.ToDictionary(kv => kv.Key, kv => kv.Value);
                return true;
            default:
                map = null!;
                return false;
        }
    }

    public static IReadOnlyList<object?> AsList(object? value) => value switch
    {
        null => [],
        string s => [s],
        IEnumerable e when !TryAsMap(value, out _) => e.Cast<object?>().ToList(),
        _ => [value]
    };
}
