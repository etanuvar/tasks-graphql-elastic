using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using HotChocolate;
using HotChocolate.Types.Pagination;
using Acme.Workflow.Tasks.Documents;
using Acme.Workflow.Tasks.Types;
using Acme.Workflow.Application.DTOs;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
// TODO: namespace'y z BaseTasksQuery, EsConnectionSearch, CursorPagingArguments, IBaseTasksElasticProvider

namespace Acme.Workflow.Api.Tests; // TODO: jak w BaseTaskQueryTests

/// <summary>
/// Testy query tasks przez BaseTasksQuery.SearchTasks na prawdziwym DI z TestApp
/// (backend uprawnień + Elasticsearch środowiska testowego).
///
/// Testy zależne od danych używają Assume: gdy dla danego typu listy jest za mało zadań,
/// test kończy się jako Inconclusive zamiast fałszywego Failed.
/// </summary>
public class BaseTaskSearchTests : ApiTestBase
{
    private const int PageSize = 5;

    private static readonly BaseTaskQueryType[] ListTypes = Enum.GetValues<BaseTaskQueryType>();

    // ---------- pomocnicze ----------

    private async Task<Connection<BaseTaskDocument>> SearchTasks(
        BaseTaskQueryType listType,
        object? where = null,
        object? order = null,
        CursorPagingArguments? paging = null)
    {
        using var serviceScope = TestApp.Services.CreateScope();
        var services = serviceScope.ServiceProvider;

        return await BaseTasksQuery.SearchTasks(
            new BaseTaskQueryDto { ListType = listType },
            where,
            order,
            paging ?? FirstPage(),
            services.GetRequiredService<EsConnectionSearch>(),
            services.GetRequiredService<IBaseTasksElasticProvider>(),
            CancellationToken.None);
    }

    private static CursorPagingArguments FirstPage(int size = PageSize) => new(size, Cursor: null, IsBackward: false);
    private static CursorPagingArguments After(string? cursor, int size = PageSize) => new(size, cursor, IsBackward: false);
    private static CursorPagingArguments Before(string? cursor, int size = PageSize) => new(size, cursor, IsBackward: true);

    /// <summary>{ field: { op: value } } — kształt jak z IFilterContext.ToDictionary().</summary>
    private static Dictionary<string, object?> Where(string field, string op, object? value) =>
        new() { [field] = new Dictionary<string, object?> { [op] = value } };

    /// <summary>[{ field: "ASC"|"DESC" }] — kształt jak z ISortingContext.ToList().</summary>
    private static List<object?> Order(string field, string direction) =>
        new() { new Dictionary<string, object?> { [field] = direction } };

    private static List<BaseTaskDocument> Nodes(Connection<BaseTaskDocument> connection) =>
        connection.Edges.Select(e => e.Node).ToList();

    private static List<Guid> Ids(Connection<BaseTaskDocument> connection) =>
        connection.Edges.Select(e => e.Node.Id).ToList();

    private static async Task<string?> ErrorCode(Func<Task> act) =>
        (await act.Should().ThrowAsync<GraphQLException>()).Which.Errors.Single().Code;

    // ---------- podstawowe ----------

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksShouldReturnAtMostPageSizeItems(BaseTaskQueryType listType)
    {
        //Act
        var connection = await SearchTasks(listType);

        //Assert
        connection.Should().NotBeNull();
        connection.Edges.Should().HaveCountLessThanOrEqualTo(PageSize);
        connection.Edges.Should().OnlyContain(e => !string.IsNullOrEmpty(e.Cursor));

        if (connection.Info.HasNextPage)
            connection.Edges.Should().HaveCount(PageSize, "a page with a next page must be full");
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksDefaultSortShouldBeTaskCreatedAtDescending(BaseTaskQueryType listType)
    {
        //Act
        var connection = await SearchTasks(listType, paging: FirstPage(20));

        //Assert
        Nodes(connection).Select(t => t.TaskCreatedAt).Should().BeInDescendingOrder();
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksOrderByPriorityDescShouldBeSorted(BaseTaskQueryType listType)
    {
        //Act
        var connection = await SearchTasks(listType, order: Order("priority", "DESC"), paging: FirstPage(20));

        //Assert
        Nodes(connection).Select(t => t.Priority).Should().BeInDescendingOrder();
    }

    // ---------- paginacja ----------

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksNextPageShouldNotOverlapWithFirstPage(BaseTaskQueryType listType)
    {
        //Arrange
        var firstPage = await SearchTasks(listType);
        Assume.That(firstPage.Info.HasNextPage, "not enough tasks for two pages");

        //Act
        var secondPage = await SearchTasks(listType, paging: After(firstPage.Info.EndCursor));

        //Assert
        Ids(secondPage).Should().NotBeEmpty();
        Ids(secondPage).Should().NotIntersectWith(Ids(firstPage));
        secondPage.Info.HasPreviousPage.Should().BeTrue();
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksBackwardFromSecondPageShouldReturnFirstPage(BaseTaskQueryType listType)
    {
        //Arrange
        var firstPage = await SearchTasks(listType);
        Assume.That(firstPage.Info.HasNextPage, "not enough tasks for two pages");
        var secondPage = await SearchTasks(listType, paging: After(firstPage.Info.EndCursor));

        //Act
        var backToFirst = await SearchTasks(listType, paging: Before(secondPage.Info.StartCursor));

        //Assert
        Ids(backToFirst).Should().Equal(Ids(firstPage));
        backToFirst.Info.HasNextPage.Should().BeTrue();
        backToFirst.Info.HasPreviousPage.Should().BeFalse();
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksCursorFromDifferentSortShouldBeRejected(BaseTaskQueryType listType)
    {
        //Arrange
        var firstPage = await SearchTasks(listType);
        Assume.That(firstPage.Info.EndCursor, Is.Not.Null, "no tasks to take a cursor from");

        //Act
        var code = await ErrorCode(() => SearchTasks(
            listType, order: Order("priority", "DESC"), paging: After(firstPage.Info.EndCursor)));

        //Assert
        code.Should().Be("INVALID_CURSOR");
    }

    [Test]
    public async Task SearchTasksGarbageCursorShouldBeRejected()
    {
        var code = await ErrorCode(() => SearchTasks(BaseTaskQueryType.MyTasks, paging: After("not-a-cursor")));

        code.Should().Be("INVALID_CURSOR");
    }

    // ---------- filtrowanie ----------

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksFilterByStatusShouldReturnOnlyMatchingTasks(BaseTaskQueryType listType)
    {
        //Arrange
        var sample = Nodes(await SearchTasks(listType)).FirstOrDefault();
        Assume.That(sample, Is.Not.Null, "no tasks to take a status from");

        //Act
        var connection = await SearchTasks(listType, where: Where("status", "eq", sample!.Status), paging: FirstPage(20));

        //Assert
        Nodes(connection).Should().NotBeEmpty().And.OnlyContain(t => t.Status == sample.Status);
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksFilterByProcessNameContainsShouldReturnOnlyMatchingTasks(BaseTaskQueryType listType)
    {
        //Arrange
        var sample = Nodes(await SearchTasks(listType)).FirstOrDefault(t => t.ProcessName is { Length: >= 3 });
        Assume.That(sample, Is.Not.Null, "no task with a process name");
        var fragment = sample!.ProcessName!.Substring(1, 2).ToUpperInvariant(); // contains jest case-insensitive

        //Act
        var connection = await SearchTasks(listType, where: Where("processName", "contains", fragment), paging: FirstPage(20));

        //Assert
        Nodes(connection).Should().NotBeEmpty()
            .And.OnlyContain(t => t.ProcessName!.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksFilterMatchingNothingShouldReturnEmptyPage(BaseTaskQueryType listType)
    {
        //Act
        var connection = await SearchTasks(listType, where: Where("processName", "eq", Guid.NewGuid().ToString()));

        //Assert
        connection.Edges.Should().BeEmpty();
        connection.Info.HasNextPage.Should().BeFalse();
    }

    [TestCaseSource(nameof(ListTypes))]
    public async Task SearchTasksFilterMatchingEverythingShouldNotWidenPermissions(BaseTaskQueryType listType)
    {
        // "finishedAt jest null LUB nie jest null" pasuje do każdego dokumentu — jeśli filtr klienta
        // byłby łączony z uprawnieniami przez OR zamiast AND, wyników byłoby więcej.
        //Arrange
        var unfiltered = await SearchTasks(listType, paging: FirstPage(20));
        var matchEverything = new Dictionary<string, object?>
        {
            ["or"] = new List<object?>
            {
                Where("finishedAt", "eq", null),
                Where("finishedAt", "neq", null)
            }
        };

        //Act
        var filtered = await SearchTasks(listType, where: matchEverything, paging: FirstPage(20));

        //Assert
        Ids(filtered).Should().Equal(Ids(unfiltered));
    }

    [Test]
    public async Task SearchTasksFilterOnFieldOutsideWhitelistShouldBeRejected()
    {
        var code = await ErrorCode(() => SearchTasks(
            BaseTaskQueryType.MyTasks, where: Where("entitled", "eq", "admin")));

        code.Should().Be("FILTER_NOT_SUPPORTED");
    }

    [Test]
    public async Task SearchTasksSortOnFieldOutsideWhitelistShouldBeRejected()
    {
        var code = await ErrorCode(() => SearchTasks(
            BaseTaskQueryType.MyTasks, order: Order("entitled", "ASC")));

        code.Should().Be("SORT_NOT_SUPPORTED");
    }
}
