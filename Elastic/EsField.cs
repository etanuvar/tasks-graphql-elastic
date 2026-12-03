using System;

namespace Tasks.GraphQL.Elastic;

public enum EsFieldKind
{
    Keyword,
    Text,     // pole text z sub-polem keyword (np. "processName" + "processName.keyword")
    Number,
    Date,
    Boolean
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

    public static EsField Keyword(string path) => new(path, EsFieldKind.Keyword);
    public static EsField TextWithKeyword(string path) => new(path, EsFieldKind.Text, $"{path}.keyword");
    public static EsField Number(string path) => new(path, EsFieldKind.Number);
    public static EsField Date(string path) => new(path, EsFieldKind.Date);
    public static EsField Bool(string path) => new(path, EsFieldKind.Boolean);
}
