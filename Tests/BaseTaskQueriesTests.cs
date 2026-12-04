using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using HotChocolate.Types;
using NUnit.Framework;
using Tasks.GraphQL.Tests.TestSupport;

namespace Tasks.GraphQL.Tests;

/// <summary>
/// Testy query `tasks` przez prawdziwy pipeline HotChocolate (paging/filtering/sorting middleware,
/// autoryzacja, resolver) z udawanym Elasticsearchem. Asercje dotyczą:
///  - JSON-a wysłanego do ES (co faktycznie poszłoby do klastra),
///  - odpowiedzi GraphQL (nodes, pageInfo, totalCount, błędy).
/// </summary>
[TestFixture]
public sealed class BaseTaskQueriesTests
{
    private static readonly DateTime T0 = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>Hit nr n: sort values jak dla domyślnego sortowania (taskCreatedAt desc, id.keyword asc).</summary>
    private static FakeHit Hit(int n) => new(
        Id: Guid.Parse($"00000000-0000-0000-0000-{n:D12}"),
        ProcessName: $"Proces {n}",
        Priority: n,
        TaskCreatedAt: T0.AddHours(n),
        Sort: new object[] { 1_700_000_000_000L + n, $"id-{n}" });

    // ---------- schemat ----------

    [Test]
    public async Task Schema_exposes_tasks_with_relay_paging_filtering_and_sorting_arguments()
    {
        var schema = await TasksSchema.CreateAsync(FakeElastic.Empty());

        var arguments = schema.Executor.Schema.QueryType.Fields["tasks"].Arguments.Select(a => a.Name);

        arguments.Should().Contain(new[] { "first", "after", "last", "before", "where", "order" });
    }

    [Test]
    public async Task Filter_input_exposes_whitelisted_fields_only()
    {
        var schema = await TasksSchema.CreateAsync(FakeElastic.Empty());

        var fields = schema.Executor.Schema
            .GetType<InputObjectType>("BaseTaskDocumentFilterInput")
            .Fields.Select(f => f.Name)
            .ToList();

        fields.Should().Contain(new[] { "processName", "state", "taskCreatedAt", "participants", "slots" });
        fields.Should().NotContain(new[] { "entitled", "version", "coreDetails" });
    }

    // ---------- filtr backendu + filtr klienta ----------

    [Test]
    public async Task Without_where_only_the_backend_permission_query_is_sent()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("{ tasks { nodes { id } } }");

        result.Errors.Should().BeEmpty();
        var query = elastic.LastSearchRequest.At("query");
        query.At("terms/participants.keyword/0")!.GetValue<string>().Should().Be(FakeBackendSearch.UserId);
        query.At("bool").Should().BeNull();
    }

    [Test]
    public async Task Client_filter_is_combined_with_backend_query_in_filter_context()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        await schema.ExecuteAsync("""
            { tasks(where: { processName: { eq: "Kredyt" } }) { nodes { id } } }
            """);

        var filter = elastic.LastSearchRequest.At("query/bool/filter")!.AsArray();
        filter.Should().HaveCount(2);
        filter.At("0/terms/participants.keyword/0")!.GetValue<string>().Should().Be(FakeBackendSearch.UserId);
        filter.At("1/term/processName.keyword/value")!.GetValue<string>().Should().Be("Kredyt");
    }

    [Test]
    public async Task Client_or_cannot_widen_results_beyond_backend_query()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        await schema.ExecuteAsync("""
            { tasks(where: { or: [{ priority: { gte: 5 } }, { handledBy: { eq: null } }] }) { nodes { id } } }
            """);

        var filter = elastic.LastSearchRequest.At("query/bool/filter")!.AsArray();
        filter.Should().HaveCount(2, "backend query and client query must be AND-ed siblings");
        filter.At("0/terms").Should().NotBeNull();
        filter.At("1/bool/should")!.AsArray().Should().HaveCount(2);
        filter.At("1/bool/minimum_should_match")!.ToString().Should().Be("1");
    }

    [Test]
    public async Task Slot_and_list_filters_are_translated_to_their_elasticsearch_paths()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        await schema.ExecuteAsync("""
            {
              tasks(where: {
                slots: { s3: { numberValue: { gte: 10000 } } }
                participants: { some: { eq: "jan.kowalski" } }
              }) { nodes { id } }
            }
            """);

        var clientFilter = elastic.LastSearchRequest.At("query/bool/filter/1");
        clientFilter.FindProperty("slots.s3.numberValue").At("gte")!.GetValue<double>().Should().Be(10000);
        clientFilter.FindProperty("term").At("participants.keyword/value")!.GetValue<string>()
            .Should().Be("jan.kowalski");
    }

    [Test]
    public async Task Filtering_on_a_field_outside_the_whitelist_is_rejected_before_querying_elasticsearch()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("""
            { tasks(where: { entitled: { some: { eq: "admin" } } }) { nodes { id } } }
            """);

        result.Errors.Should().NotBeEmpty();
        elastic.SearchRequests.Should().BeEmpty();
    }

    // ---------- sortowanie ----------

    [Test]
    public async Task Default_sort_is_task_created_at_desc_with_id_tie_breaker()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        await schema.ExecuteAsync("{ tasks { nodes { id } } }");

        var request = elastic.LastSearchRequest;
        request.At("sort/0/taskCreatedAt/order")!.GetValue<string>().Should().Be("desc");
        request.At("sort/1/id.keyword/order")!.GetValue<string>().Should().Be("asc");
        request.At("sort")!.AsArray().Should().HaveCount(2);
    }

    [Test]
    public async Task Order_argument_is_translated_and_tie_breaker_is_appended()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        await schema.ExecuteAsync("""
            { tasks(order: [{ priority: DESC }, { processName: ASC }]) { nodes { id } } }
            """);

        var sort = elastic.LastSearchRequest.At("sort")!.AsArray();
        sort.Should().HaveCount(3);
        sort.At("0/priority/order")!.GetValue<string>().Should().Be("desc");
        sort.At("1/processName.keyword/order")!.GetValue<string>().Should().Be("asc");
        sort.At("2/id.keyword/order")!.GetValue<string>().Should().Be("asc");
    }

    // ---------- paginacja ----------

    [Test]
    public async Task First_page_returns_page_size_items_and_reports_next_page()
    {
        var elastic = FakeElastic.WithHits(42, Hit(1), Hit(2), Hit(3)); // 3 = pageSize + 1
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("""
            {
              tasks(first: 2) {
                totalCount
                pageInfo { hasNextPage hasPreviousPage startCursor endCursor }
                nodes { processName }
              }
            }
            """);

        result.Errors.Should().BeEmpty();
        elastic.LastSearchRequest.At("size")!.GetValue<int>().Should().Be(3);
        elastic.LastSearchRequest.At("track_total_hits")!.GetValue<bool>().Should().BeTrue();

        var tasks = result.Tasks;
        tasks.At("totalCount")!.GetValue<int>().Should().Be(42);
        tasks.At("nodes")!.AsArray().Select(n => n.At("processName")!.GetValue<string>())
            .Should().Equal("Proces 1", "Proces 2");
        tasks.At("pageInfo/hasNextPage")!.GetValue<bool>().Should().BeTrue();
        tasks.At("pageInfo/hasPreviousPage")!.GetValue<bool>().Should().BeFalse();
        tasks.At("pageInfo/endCursor")!.GetValue<string>().Should().NotBeNullOrEmpty();
    }

    [Test]
    public async Task Last_page_reports_no_next_page()
    {
        var elastic = FakeElastic.WithHits(2, Hit(1), Hit(2));
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("{ tasks(first: 2) { pageInfo { hasNextPage } nodes { id } } }");

        result.Tasks.At("nodes")!.AsArray().Should().HaveCount(2);
        result.Tasks.At("pageInfo/hasNextPage")!.GetValue<bool>().Should().BeFalse();
    }

    [Test]
    public async Task After_cursor_is_sent_as_search_after_with_the_sort_values_of_that_edge()
    {
        var elastic = FakeElastic.WithHits(42, Hit(1), Hit(2), Hit(3));
        var schema = await TasksSchema.CreateAsync(elastic);

        var firstPage = await schema.ExecuteAsync("{ tasks(first: 2) { pageInfo { endCursor } } }");
        var endCursor = firstPage.Tasks.At("pageInfo/endCursor")!.GetValue<string>();

        var secondPage = await schema.ExecuteAsync(
            $$"""{ tasks(first: 2, after: "{{endCursor}}") { pageInfo { hasPreviousPage } } }""");

        secondPage.Errors.Should().BeEmpty();
        var searchAfter = elastic.LastSearchRequest.At("search_after")!.AsArray();
        searchAfter.At("0")!.GetValue<long>().Should().Be(1_700_000_000_002L);   // sort values Hit(2)
        searchAfter.At("1")!.GetValue<string>().Should().Be("id-2");
        secondPage.Tasks.At("pageInfo/hasPreviousPage")!.GetValue<bool>().Should().BeTrue();
    }

    [Test]
    public async Task Cursor_from_a_different_sort_order_is_rejected()
    {
        var elastic = FakeElastic.WithHits(42, Hit(1), Hit(2), Hit(3));
        var schema = await TasksSchema.CreateAsync(elastic);

        var firstPage = await schema.ExecuteAsync("{ tasks(first: 2) { pageInfo { endCursor } } }");
        var endCursor = firstPage.Tasks.At("pageInfo/endCursor")!.GetValue<string>();

        var result = await schema.ExecuteAsync(
            $$"""{ tasks(first: 2, after: "{{endCursor}}", order: [{ priority: DESC }]) { nodes { id } } }""");

        result.ErrorCodes.Should().Contain("INVALID_CURSOR");
        elastic.SearchRequests.Should().HaveCount(1, "the second query must not reach Elasticsearch");
    }

    [Test]
    public async Task Garbage_cursor_is_rejected()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("""{ tasks(after: "not-a-cursor") { nodes { id } } }""");

        result.ErrorCodes.Should().Contain("INVALID_CURSOR");
        elastic.SearchRequests.Should().BeEmpty();
    }

    [Test]
    public async Task Backward_paging_reverses_sort_for_elasticsearch_and_restores_order_in_result()
    {
        // ES dostaje odwrócone sortowanie, więc zwraca hity "od końca": 3, 2, 1.
        var elastic = FakeElastic.WithHits(42, Hit(3), Hit(2), Hit(1));
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("""
            { tasks(last: 2) { pageInfo { hasNextPage hasPreviousPage } nodes { processName } } }
            """);

        result.Errors.Should().BeEmpty();
        var request = elastic.LastSearchRequest;
        request.At("sort/0/taskCreatedAt/order")!.GetValue<string>().Should().Be("asc");
        request.At("sort/0/taskCreatedAt/missing")!.GetValue<string>().Should().Be("_first");
        request.At("sort/1/id.keyword/order")!.GetValue<string>().Should().Be("desc");

        result.Tasks.At("nodes")!.AsArray().Select(n => n.At("processName")!.GetValue<string>())
            .Should().Equal("Proces 2", "Proces 3");
        result.Tasks.At("pageInfo/hasPreviousPage")!.GetValue<bool>().Should().BeTrue();
        result.Tasks.At("pageInfo/hasNextPage")!.GetValue<bool>().Should().BeFalse();
    }

    [Test]
    public async Task First_and_last_together_are_rejected()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("{ tasks(first: 2, last: 2) { nodes { id } } }");

        // Kod błędu może pochodzić z naszego CursorPagingArguments (PAGINATION_INVALID)
        // albo z walidacji paging middleware HotChocolate — ważne, że ES nie jest odpytywany.
        result.Errors.Should().NotBeEmpty();
        elastic.SearchRequests.Should().BeEmpty();
    }

    // ---------- bezpieczeństwo i błędy ----------

    [Test]
    public async Task Anonymous_user_is_rejected_before_querying_elasticsearch()
    {
        var elastic = FakeElastic.Empty();
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("{ tasks { nodes { id } } }", TestUsers.Anonymous());

        result.ErrorCodes.Should().Contain("AUTH_NOT_AUTHENTICATED");
        elastic.SearchRequests.Should().BeEmpty();
    }

    [Test]
    public async Task Missing_backend_permission_query_fails_closed()
    {
        var elastic = FakeElastic.Empty();
        var backend = new FakeBackendSearch { Query = _ => null };
        var schema = await TasksSchema.CreateAsync(elastic, backend);

        var result = await schema.ExecuteAsync("{ tasks { nodes { id } } }");

        result.Errors.Should().NotBeEmpty();
        elastic.SearchRequests.Should().BeEmpty("an empty permission query would expose every task");
    }

    [Test]
    public async Task Elasticsearch_error_is_reported_as_search_failed()
    {
        var elastic = FakeElastic.Failing(400);
        var schema = await TasksSchema.CreateAsync(elastic);

        var result = await schema.ExecuteAsync("{ tasks { nodes { id } } }");

        result.ErrorCodes.Should().Contain("SEARCH_FAILED");
    }
}
