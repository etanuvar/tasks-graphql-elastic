using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HotChocolate;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Tasks.GraphQL.Elastic.Paging;

/// <summary>
/// Kursor = base64url(JSON { s: odcisk sortowania, v: wartości sort z hita }).
/// Wartości v idą prosto do search_after.
/// </summary>
internal static class EsCursor
{
    // DateParseHandling.None: wartość sortowania keyword wyglądająca jak data ma zostać stringiem.
    private static readonly JsonSerializerSettings Settings = new()
    {
        DateParseHandling = DateParseHandling.None,
        NullValueHandling = NullValueHandling.Include
    };

    private sealed class Payload
    {
        [JsonProperty("s")] public string? SortFingerprint { get; set; }
        [JsonProperty("v")] public object?[]? Values { get; set; }
    }

    public static string Encode(string sortFingerprint, IEnumerable<object?> sortValues)
    {
        var payload = new Payload { SortFingerprint = sortFingerprint, Values = sortValues.ToArray() };
        var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload, Settings));
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static List<object?> Decode(string cursor, string expectedFingerprint)
    {
        Payload? payload;
        try
        {
            var b64 = cursor.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
            payload = JsonConvert.DeserializeObject<Payload>(json, Settings);
        }
        catch (Exception)
        {
            throw Error("The cursor is invalid.");
        }

        if (payload?.Values is null || payload.SortFingerprint != expectedFingerprint)
            throw Error("The cursor does not match the current sort order.");

        // Newtonsoft zwraca prymitywy (long/double/string/bool) — tylko obiekty/tablice są niedozwolone.
        return payload.Values.Select(v => v is JToken ? throw Error("The cursor is invalid.") : v).ToList();
    }

    private static GraphQLException Error(string message) =>
        GraphQLErrors.Create(message, "INVALID_CURSOR");
}
