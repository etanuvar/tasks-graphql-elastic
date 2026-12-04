using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using HotChocolate;
using Nest;
using NUnit.Framework;
using Tasks.GraphQL.Elastic;

namespace Tasks.GraphQL.Tests;

/// <summary>Testy jednostkowe tłumaczenia `order` (jak z ISortingContext.ToList()) na sortowanie ES.</summary>
[TestFixture]
public sealed class ElasticSortTranslatorTests
{
    private static readonly ElasticSortTranslator Translator = BaseTaskEsFields.Search.Sort;

    private static List<object?> Order(params (string Field, string Direction)[] items) =>
        items.Select(i => (object?)new Dictionary<string, object?> { [i.Field] = i.Direction }).ToList();

    private static string Code(Action act) =>
        act.Should().Throw<GraphQLException>().Which.Errors.Single().Code!;

    [Test]
    public void No_order_falls_back_to_default_sort_plus_tie_breaker()
    {
        var specs = Translator.Translate(null);

        specs.Should().Equal(
            new EsSortSpec("taskCreatedAt", Descending: true),
            new EsSortSpec("id.keyword", Descending: false));
    }

    [Test]
    public void Text_fields_are_sorted_by_keyword_sub_field_and_tie_breaker_is_appended()
    {
        var specs = Translator.Translate(Order(("priority", "DESC"), ("processName", "ASC")));

        specs.Should().Equal(
            new EsSortSpec("priority", Descending: true),
            new EsSortSpec("processName.keyword", Descending: false),
            new EsSortSpec("id.keyword", Descending: false));
    }

    [Test]
    public void Tie_breaker_is_not_duplicated_when_already_requested()
    {
        var specs = Translator.Translate(Order(("id", "DESC")));

        specs.Should().ContainSingle().Which.Should().Be(new EsSortSpec("id.keyword", Descending: true));
    }

    [Test]
    public void Nested_slot_sort_uses_dotted_path()
    {
        var order = new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["slots"] = new Dictionary<string, object?>
                {
                    ["s3"] = new Dictionary<string, object?> { ["numberValue"] = "DESC" }
                }
            }
        };

        Translator.Translate(order)[0].Should().Be(new EsSortSpec("slots.s3.numberValue", Descending: true));
    }

    [Test]
    public void Reverse_flips_direction_and_missing_placement()
    {
        var specs = Translator.Translate(Order(("priority", "DESC")));

        var forward = ElasticSortTranslator.ToNest(specs, reverse: false).Cast<FieldSort>().ToList();
        var backward = ElasticSortTranslator.ToNest(specs, reverse: true).Cast<FieldSort>().ToList();

        forward[0].Order.Should().Be(SortOrder.Descending);
        forward[0].Missing.Should().Be("_last");
        backward[0].Order.Should().Be(SortOrder.Ascending);
        backward[0].Missing.Should().Be("_first");
        backward[1].Order.Should().Be(SortOrder.Descending, "the tie-breaker is reversed too");
    }

    [Test]
    public void Fingerprint_is_stable_for_the_same_sort_and_differs_for_another()
    {
        var a = ElasticSortTranslator.Fingerprint(Translator.Translate(Order(("priority", "DESC"))));
        var b = ElasticSortTranslator.Fingerprint(Translator.Translate(Order(("priority", "DESC"))));
        var c = ElasticSortTranslator.Fingerprint(Translator.Translate(Order(("priority", "ASC"))));

        a.Should().Be(b);
        a.Should().NotBe(c);
    }

    [Test]
    public void Unknown_direction_is_rejected()
    {
        Code(() => Translator.Translate(Order(("priority", "SIDEWAYS")))).Should().Be("SORT_NOT_SUPPORTED");
    }

    [Test]
    public void Field_outside_the_whitelist_is_rejected()
    {
        Code(() => Translator.Translate(Order(("entitled", "ASC")))).Should().Be("SORT_NOT_SUPPORTED");
    }
}
