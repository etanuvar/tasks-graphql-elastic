using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Elasticsearch.Net;
using FluentAssertions;
using HotChocolate;
using Nest;
using NUnit.Framework;
using Tasks.GraphQL.Elastic;
using Tasks.GraphQL.Tests.TestSupport;

namespace Tasks.GraphQL.Tests;

/// <summary>
/// Testy jednostkowe tłumaczenia `where` (w postaci jak z IFilterContext.ToDictionary())
/// na zapytanie NEST. Asercje na JSON-ie, który NEST wysłałby do ES.
/// </summary>
[TestFixture]
public sealed class ElasticFilterTranslatorTests
{
    private static readonly ElasticFilterTranslator Translator = new(BaseTaskEsFields.Map);
    private static readonly IElasticClient Client = new ElasticClient();

    private static Dictionary<string, object?> Where(string field, string op, object? value) =>
        new() { [field] = new Dictionary<string, object?> { [op] = value } };

    private static JsonNode Translate(Dictionary<string, object?> where)
    {
        var query = Translator.Translate(where);
        query.Should().NotBeNull();
        return JsonNode.Parse(Client.RequestResponseSerializer.SerializeToString(query))!;
    }

    private static string Code(Action act) =>
        act.Should().Throw<GraphQLException>().Which.Errors.Single().Code!;

    [Test]
    public void Empty_or_missing_where_produces_no_query()
    {
        Translator.Translate(null).Should().BeNull();
        Translator.Translate(new Dictionary<string, object?>()).Should().BeNull();
    }

    [Test]
    public void Eq_on_text_field_uses_keyword_sub_field()
    {
        var json = Translate(Where("processName", "eq", "Kredyt"));

        json.At("term/processName.keyword/value")!.GetValue<string>().Should().Be("Kredyt");
    }

    [Test]
    public void Eq_null_means_field_does_not_exist()
    {
        var json = Translate(Where("finishedAt", "eq", null));

        json.At("bool/must_not/0/exists/field")!.GetValue<string>().Should().Be("finishedAt");
    }

    [Test]
    public void Neq_wraps_term_in_must_not()
    {
        var json = Translate(Where("state", "neq", (short)3));

        json.At("bool/must_not/0/term/state/value")!.GetValue<int>().Should().Be(3);
    }

    [Test]
    public void Contains_is_case_insensitive_wildcard_with_escaped_special_characters()
    {
        var json = Translate(Where("processName", "contains", "50*% rabat?"));

        var wildcard = json.At("wildcard/processName.keyword")!;
        wildcard.At("value")!.GetValue<string>().Should().Be(@"*50\*% rabat\?*");
        wildcard.At("case_insensitive")!.GetValue<bool>().Should().BeTrue();
    }

    [Test]
    public void StartsWith_is_case_insensitive_prefix()
    {
        var json = Translate(Where("moduleName", "startsWith", "kre"));

        json.At("prefix/moduleName.keyword/value")!.GetValue<string>().Should().Be("kre");
        json.At("prefix/moduleName.keyword/case_insensitive")!.GetValue<bool>().Should().BeTrue();
    }

    [Test]
    public void In_with_guids_uses_lowercase_D_format()
    {
        var id = Guid.Parse("0731EDA5-B9E5-48DC-ADCF-93AD83060D03");

        var json = Translate(Where("instanceId", "in", new List<object?> { id }));

        json.At("terms/instanceId.keyword/0")!.GetValue<string>().Should().Be("0731eda5-b9e5-48dc-adcf-93ad83060d03");
    }

    [Test]
    public void In_with_empty_list_matches_nothing()
    {
        var json = Translate(Where("status", "in", new List<object?>()));

        json.At("match_none").Should().NotBeNull();
    }

    [Test]
    public void In_with_too_many_values_is_rejected()
    {
        var values = Enumerable.Range(0, 1001).Cast<object?>().ToList();

        Code(() => Translator.Translate(Where("priority", "in", values))).Should().Be("FILTER_NOT_SUPPORTED");
    }

    [Test]
    public void Date_comparison_is_a_range_query_in_utc()
    {
        var unspecified = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Unspecified);

        var json = Translate(Where("taskCreatedAt", "gte", unspecified));

        json.At("range/taskCreatedAt/gte")!.GetValue<string>().Should().StartWith("2026-11-01T00:00:00");
    }

    [Test]
    public void Negated_comparison_wraps_range_in_must_not()
    {
        var json = Translate(Where("priority", "ngt", 5));

        json.At("bool/must_not/0/range/priority/gt")!.GetValue<double>().Should().Be(5);
    }

    [Test]
    public void Nested_slot_path_is_flattened_to_dotted_elasticsearch_field()
    {
        var where = new Dictionary<string, object?>
        {
            ["slots"] = new Dictionary<string, object?>
            {
                ["s7"] = new Dictionary<string, object?>
                {
                    ["boolValue"] = new Dictionary<string, object?> { ["eq"] = true }
                }
            }
        };

        var json = Translate(where);

        json.At("term/slots.s7.boolValue/value")!.GetValue<bool>().Should().BeTrue();
    }

    [Test]
    public void Range_on_boolean_field_is_rejected()
    {
        var where = new Dictionary<string, object?>
        {
            ["slots"] = new Dictionary<string, object?>
            {
                ["s7"] = new Dictionary<string, object?>
                {
                    ["boolValue"] = new Dictionary<string, object?> { ["gt"] = true }
                }
            }
        };

        Code(() => Translator.Translate(where)).Should().Be("FILTER_NOT_SUPPORTED");
    }

    [Test]
    public void List_some_and_none_are_term_and_negated_term()
    {
        var some = Translate(new Dictionary<string, object?>
        {
            ["participants"] = new Dictionary<string, object?>
            {
                ["some"] = new Dictionary<string, object?> { ["eq"] = "jan" }
            }
        });
        var none = Translate(new Dictionary<string, object?>
        {
            ["participants"] = new Dictionary<string, object?>
            {
                ["none"] = new Dictionary<string, object?> { ["eq"] = "jan" }
            }
        });

        some.At("term/participants.keyword/value")!.GetValue<string>().Should().Be("jan");
        none.At("bool/must_not/0/term/participants.keyword/value")!.GetValue<string>().Should().Be("jan");
    }

    [Test]
    public void List_all_is_not_supported()
    {
        var where = new Dictionary<string, object?>
        {
            ["keywords"] = new Dictionary<string, object?>
            {
                ["all"] = new Dictionary<string, object?> { ["eq"] = "x" }
            }
        };

        Code(() => Translator.Translate(where)).Should().Be("FILTER_NOT_SUPPORTED");
    }

    [Test]
    public void And_and_or_are_translated_to_bool_filter_and_should()
    {
        var where = new Dictionary<string, object?>
        {
            ["or"] = new List<object?>
            {
                Where("priority", "gte", 5),
                Where("handledBy", "eq", null)
            },
            ["state"] = new Dictionary<string, object?> { ["eq"] = (short)1 }
        };

        var json = Translate(where);

        var filter = json.At("bool/filter")!.AsArray();
        filter.Should().HaveCount(2);
        filter.At("0/bool/should")!.AsArray().Should().HaveCount(2);
        filter.At("1/term/state/value")!.GetValue<int>().Should().Be(1);
    }

    [Test]
    public void Field_outside_the_whitelist_is_rejected()
    {
        Code(() => Translator.Translate(Where("entitled", "eq", "admin"))).Should().Be("FILTER_NOT_SUPPORTED");
    }
}
