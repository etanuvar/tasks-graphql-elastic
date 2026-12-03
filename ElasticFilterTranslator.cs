using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HotChocolate;
using Nest;

namespace Tasks.GraphQL.Elastic;

/// <summary>
/// Tłumaczy argument `where` (IFilterContext.ToDictionary()) na zapytanie NEST.
/// Obsługuje: and/or, eq/neq, in/nin, contains/ncontains, startsWith/nstartsWith,
/// gt/gte/lt/lte (+ zanegowane), eq: null / neq: null, pola zagnieżdżone (object).
/// Wszystko trafia do kontekstu filter (bez scoringu, cache'owalne).
/// </summary>
public sealed class ElasticFilterTranslator
{
    private const int MaxDepth = 8;
    private const int MaxInValues = 1000;

    private readonly IReadOnlyDictionary<string, EsField> _fields;

    public ElasticFilterTranslator(IReadOnlyDictionary<string, EsField> fields) => _fields = fields;

    /// <returns>null, gdy klient nie podał filtra.</returns>
    public QueryContainer? Translate(object? where)
    {
        if (!InputMaps.TryAsMap(where, out var root) || root.Count == 0)
            return null;

        return VisitObject(root, prefix: null, depth: 0);
    }

    private QueryContainer VisitObject(IReadOnlyDictionary<string, object?> obj, string? prefix, int depth)
    {
        if (depth > MaxDepth)
            throw Error("The filter is nested too deeply.");

        var clauses = new List<QueryContainer>();

        foreach (var (key, value) in obj)
        {
            switch (key)
            {
                case "and":
                    foreach (var item in InputMaps.AsList(value))
                        clauses.Add(VisitObject(RequireMap(item, key), prefix, depth + 1));
                    break;

                case "or":
                    var should = InputMaps.AsList(value)
                        .Select(item => VisitObject(RequireMap(item, key), prefix, depth + 1))
                        .ToList();
                    if (should.Count > 0)
                        clauses.Add(new BoolQuery { Should = should, MinimumShouldMatch = 1 });
                    break;

                default:
                    var path = prefix is null ? key : $"{prefix}.{key}";
                    if (_fields.TryGetValue(path, out var field))
                    {
                        clauses.AddRange(VisitOperations(path, field, RequireMap(value, path)));
                    }
                    else if (InputMaps.TryAsMap(value, out var nested))
                    {
                        // obiekt zagnieżdżony: assignee: { name: { eq: "x" } } -> "assignee.name"
                        clauses.Add(VisitObject(nested, path, depth + 1));
                    }
                    else
                    {
                        throw Error($"Filtering on '{path}' is not supported.");
                    }
                    break;
            }
        }

        return clauses.Count == 1
            ? clauses[0]
            : new BoolQuery { Filter = clauses };
    }

    private IEnumerable<QueryContainer> VisitOperations(
        string gqlPath, EsField field, IReadOnlyDictionary<string, object?> operations)
    {
        foreach (var (op, value) in operations)
        {
            yield return op switch
            {
                "eq"          => value is null ? Not(Exists(field)) : Term(field, value),
                "neq"         => value is null ? Exists(field) : Not(Term(field, value)),
                "in"          => Terms(field, value),
                "nin"         => Not(Terms(field, value)),
                "contains"    => Wildcard(field, $"*{EscapeWildcard(AsString(value, gqlPath, op))}*"),
                "ncontains"   => Not(Wildcard(field, $"*{EscapeWildcard(AsString(value, gqlPath, op))}*")),
                "startsWith"  => Prefix(field, AsString(value, gqlPath, op)),
                "nstartsWith" => Not(Prefix(field, AsString(value, gqlPath, op))),
                "gt" or "gte" or "lt" or "lte"
                              => Range(field, op, value, gqlPath),
                "ngt" or "ngte" or "nlt" or "nlte"
                              => Not(Range(field, op[1..], value, gqlPath)),

                // Tablice skalarów (np. participants, keywords). ES "spłaszcza" tablice,
                // więc some: { eq: x } to zwykły term na polu tablicowym.
                "some"        => AllOf(VisitOperations(gqlPath, field, RequireMap(value, gqlPath))),
                "none"        => Not(AllOf(VisitOperations(gqlPath, field, RequireMap(value, gqlPath)))),
                "any"         => value is true ? Exists(field) : Not(Exists(field)),
                "all"         => throw Error($"Operation 'all' on '{gqlPath}' is not supported."),
                _ => throw Error($"Operation '{op}' on '{gqlPath}' is not supported.")
            };
        }
    }

    // ---------- budowanie zapytań NEST ----------
    // IsVerbatim = true: NEST domyślnie po cichu WYRZUCA zapytania "conditionless"
    // (np. term z pustym stringiem), co zmieniałoby semantykę filtra.

    private static QueryContainer Term(EsField f, object value) =>
        new TermQuery { Field = f.ExactPath, Value = ToEsValue(f, value), IsVerbatim = true };

    private static QueryContainer Terms(EsField f, object? value)
    {
        var values = InputMaps.AsList(value).Where(v => v is not null).Select(v => ToEsValue(f, v!)).ToList();
        if (values.Count > MaxInValues)
            throw Error($"The 'in' operation accepts at most {MaxInValues} values.");

        // in: [] -> nic nie pasuje (jak w SQL), a nie "match all"
        return values.Count == 0
            ? new MatchNoneQuery()
            : new TermsQuery { Field = f.ExactPath, Terms = values, IsVerbatim = true };
    }

    private static QueryContainer Wildcard(EsField f, string pattern) =>
        new WildcardQuery { Field = f.ExactPath, Value = pattern, CaseInsensitive = true, IsVerbatim = true };

    private static QueryContainer Prefix(EsField f, string value) =>
        new PrefixQuery { Field = f.ExactPath, Value = value, CaseInsensitive = true, IsVerbatim = true };

    private static QueryContainer Exists(EsField f) => new ExistsQuery { Field = f.ExactPath };

    private static QueryContainer Not(QueryContainer q) => new BoolQuery { MustNot = [q] };

    private static QueryContainer AllOf(IEnumerable<QueryContainer> queries)
    {
        var list = queries.ToList();
        return list.Count == 1 ? list[0] : new BoolQuery { Filter = list };
    }

    private static QueryContainer Range(EsField f, string op, object? value, string gqlPath)
    {
        if (value is null)
            throw Error($"Operation '{op}' on '{gqlPath}' requires a value.");

        switch (f.Kind)
        {
            case EsFieldKind.Boolean:
                throw Error($"Operation '{op}' is not supported on boolean field '{gqlPath}'.");

            case EsFieldKind.Date:
            {
                var dm = DateMath.Anchored(ToUtc(value));
                var q = new DateRangeQuery { Field = f.Path };
                switch (op)
                {
                    case "gt": q.GreaterThan = dm; break;
                    case "gte": q.GreaterThanOrEqualTo = dm; break;
                    case "lt": q.LessThan = dm; break;
                    case "lte": q.LessThanOrEqualTo = dm; break;
                }
                return q;
            }
            case EsFieldKind.Number:
            {
                var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                var q = new NumericRangeQuery { Field = f.Path };
                switch (op)
                {
                    case "gt": q.GreaterThan = d; break;
                    case "gte": q.GreaterThanOrEqualTo = d; break;
                    case "lt": q.LessThan = d; break;
                    case "lte": q.LessThanOrEqualTo = d; break;
                }
                return q;
            }
            default:
            {
                var s = AsString(value, gqlPath, op);
                var q = new TermRangeQuery { Field = f.ExactPath };
                switch (op)
                {
                    case "gt": q.GreaterThan = s; break;
                    case "gte": q.GreaterThanOrEqualTo = s; break;
                    case "lt": q.LessThan = s; break;
                    case "lte": q.LessThanOrEqualTo = s; break;
                }
                return q;
            }
        }
    }

    // ---------- konwersje ----------

    private static object ToEsValue(EsField f, object value) => value switch
    {
        // Guid z Newtonsoft trafia do indeksu w formacie "D" (małe litery, z myślnikami).
        Guid g => g.ToString("D"),
        // Enumy: jako liczba dla pól liczbowych, jako nazwa dla keyword.
        Enum e when f.Kind == EsFieldKind.Number => Convert.ToInt64(e, CultureInfo.InvariantCulture),
        Enum e => e.ToString(),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.UtcDateTime,
        DateTime dt => ToUtc(dt),
        _ => value
    };

    private static DateTime ToUtc(object value) => value switch
    {
        DateTime { Kind: DateTimeKind.Unspecified } dt => DateTime.SpecifyKind(dt, DateTimeKind.Utc),
        DateTime dt => dt.ToUniversalTime(),
        DateTimeOffset dto => dto.UtcDateTime,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        string s => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture).UtcDateTime,
        _ => throw Error($"Value '{value}' is not a valid date.")
    };

    private static string AsString(object? value, string gqlPath, string op) =>
        value?.ToString() ?? throw Error($"Operation '{op}' on '{gqlPath}' requires a value.");

    private static string EscapeWildcard(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c is '*' or '?' or '\\') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static IReadOnlyDictionary<string, object?> RequireMap(object? value, string context) =>
        InputMaps.TryAsMap(value, out var map) ? map : throw Error($"Invalid filter value for '{context}'.");

    private static GraphQLException Error(string message) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode("FILTER_NOT_SUPPORTED").Build());
}
