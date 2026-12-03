using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HotChocolate;

namespace Tasks.GraphQL.Elastic;

/// <summary>
/// Kursor = base64url(JSON { s: odcisk sortowania, v: wartości sort z hita }).
/// Wartości v idą prosto do search_after.
/// </summary>
internal static class EsCursor
{
    private sealed record Payload(string S, object?[] V);

    public static string Encode(string sortFingerprint, IEnumerable<object?> sortValues)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(new Payload(sortFingerprint, sortValues.ToArray()));
        return Convert.ToBase64String(json).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static List<object?> Decode(string cursor, string expectedFingerprint)
    {
        Payload? payload;
        try
        {
            var b64 = cursor.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            payload = JsonSerializer.Deserialize<Payload>(Convert.FromBase64String(b64));
        }
        catch (Exception)
        {
            throw Error("The cursor is invalid.");
        }

        if (payload is null || payload.S != expectedFingerprint)
            throw Error("The cursor does not match the current sort order.");

        // System.Text.Json zwraca JsonElement — NEST musi dostać prymitywy.
        return payload.V.Select(v => v is JsonElement e ? FromJson(e) : v).ToList();
    }

    private static object? FromJson(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => e.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when e.TryGetInt64(out var l) => l,   // daty ES zwraca jako epoch millis (long)
        JsonValueKind.Number => e.GetDouble(),
        _ => throw Error("The cursor is invalid.")
    };

    private static GraphQLException Error(string message) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode("INVALID_CURSOR").Build());
}
