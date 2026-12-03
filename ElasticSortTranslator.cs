using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using HotChocolate;
using Nest;

namespace Tasks.GraphQL.Elastic;

public sealed record EsSortSpec(string Field, bool Descending);

/// <summary>
/// Tłumaczy argument `order` (ISortingContext.ToList()) na listę sortowań ES.
/// Zawsze dokłada tie-breaker, żeby search_after był deterministyczny.
/// </summary>
public sealed class ElasticSortTranslator
{
    private readonly IReadOnlyDictionary<string, EsField> _fields;
    private readonly EsSortSpec _defaultSort;
    private readonly string _tieBreaker;

    public ElasticSortTranslator(
        IReadOnlyDictionary<string, EsField> fields,
        EsSortSpec defaultSort,
        string tieBreakerField)
    {
        _fields = fields;
        _defaultSort = defaultSort;
        _tieBreaker = tieBreakerField;
    }

    public IReadOnlyList<EsSortSpec> Translate(object? order)
    {
        var specs = new List<EsSortSpec>();

        foreach (var item in InputMaps.AsList(order))
        {
            if (InputMaps.TryAsMap(item, out var map))
                Visit(map, prefix: null, specs);
        }

        if (specs.Count == 0)
            specs.Add(_defaultSort);

        if (!specs.Any(s => s.Field == _tieBreaker))
            specs.Add(new EsSortSpec(_tieBreaker, Descending: false));

        return specs;
    }

    private void Visit(IReadOnlyDictionary<string, object?> map, string? prefix, List<EsSortSpec> specs)
    {
        foreach (var (key, value) in map)
        {
            var path = prefix is null ? key : $"{prefix}.{key}";

            if (_fields.TryGetValue(path, out var field))
            {
                var dir = value?.ToString()?.ToUpperInvariant();
                var desc = dir switch
                {
                    "ASC" => false,
                    "DESC" => true,
                    _ => throw Error($"Unknown sort direction '{value}' for '{path}'.")
                };
                specs.Add(new EsSortSpec(field.ExactPath, desc));
            }
            else if (InputMaps.TryAsMap(value, out var nested))
            {
                Visit(nested, path, specs);
            }
            else
            {
                throw Error($"Sorting on '{path}' is not supported.");
            }
        }
    }

    /// <summary>
    /// Buduje sortowanie NEST. reverse = true przy paginacji wstecz (last/before).
    /// Missing jest ustawiane jawnie, żeby kolejność nulli była spójna po odwróceniu.
    /// </summary>
    public static IList<ISort> ToNest(IReadOnlyList<EsSortSpec> specs, bool reverse) =>
        specs.Select(s => (ISort)new FieldSort
        {
            Field = s.Field,
            Order = s.Descending ^ reverse ? SortOrder.Descending : SortOrder.Ascending,
            Missing = reverse ? "_first" : "_last"
        }).ToList();

    /// <summary>Odcisk specyfikacji sortowania — kursor jest ważny tylko dla tego samego sortowania.</summary>
    public static string Fingerprint(IReadOnlyList<EsSortSpec> specs)
    {
        var raw = string.Join('|', specs.Select(s => $"{s.Field}:{(s.Descending ? "d" : "a")}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)), 0, 8);
    }

    private static GraphQLException Error(string message) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode("SORT_NOT_SUPPORTED").Build());
}
