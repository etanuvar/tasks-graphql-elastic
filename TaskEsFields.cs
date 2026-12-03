using System;
using System.Collections.Generic;

namespace Tasks.GraphQL.Elastic;

public enum EsFieldKind
{
    Keyword,
    Text,     // pole text z sub-polem keyword (np. "title" + "title.keyword")
    Number,
    Date
}

/// <param name="Path">Ścieżka pola w indeksie ES.</param>
/// <param name="Kind">Typ pola w mappingu.</param>
/// <param name="KeywordPath">Dla Text: sub-pole keyword używane do eq/in/contains/sortowania.</param>
public sealed record EsField(string Path, EsFieldKind Kind, string? KeywordPath = null)
{
    /// <summary>Pole, na którym robimy term/terms/wildcard/prefix/sort.</summary>
    public string ExactPath => Kind == EsFieldKind.Text
        ? KeywordPath ?? throw new InvalidOperationException($"Field '{Path}' has no keyword sub-field.")
        : Path;
}

/// <summary>
/// Whitelista: nazwa pola w GraphQL (camelCase, ścieżka z kropkami dla obiektów zagnieżdżonych)
/// -> pole w Elasticsearchu. Wszystko, czego tu nie ma, kończy się błędem przy filtrowaniu/sortowaniu.
/// Musi być spójna z TaskFilterInputType / TaskSortInputType.
/// </summary>
public static class TaskEsFields
{
    public const string IndexName = "tasks";

    /// <summary>
    /// Unikalne pole keyword dokładane zawsze jako ostatni klucz sortowania — wymagane,
    /// żeby search_after było deterministyczne. Nie używaj _id (sortowanie po _id jest kosztowne/wyłączone).
    /// </summary>
    public const string TieBreakerField = "id";

    public static readonly IReadOnlyDictionary<string, EsField> Map =
        new Dictionary<string, EsField>(StringComparer.Ordinal)
        {
            ["id"]         = new("id", EsFieldKind.Keyword),
            ["title"]      = new("title", EsFieldKind.Text, KeywordPath: "title.keyword"),
            ["status"]     = new("status", EsFieldKind.Keyword),
            ["assigneeId"] = new("assigneeId", EsFieldKind.Keyword),
            ["priority"]   = new("priority", EsFieldKind.Number),
            ["createdAt"]  = new("createdAt", EsFieldKind.Date),
            ["dueDate"]    = new("dueDate", EsFieldKind.Date),
            // przykład obiektu zagnieżdżonego (object, nie nested):
            // ["assignee.name"] = new("assignee.name", EsFieldKind.Text, "assignee.name.keyword"),
        };
}
