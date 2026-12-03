using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Data;
using HotChocolate.Data.Filters;
using HotChocolate.Data.Sorting;
using HotChocolate.Resolvers;
using HotChocolate.Types;
using HotChocolate.Types.Pagination;
using Microsoft.Extensions.Logging;
using Nest;
using Acme.Workflow.Tasks.Documents;
using Tasks.GraphQL.Elastic;

namespace Tasks.GraphQL;

[ExtendObjectType(OperationTypeNames.Query)]
public sealed class BaseTaskQueries
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    private static readonly ElasticFilterTranslator FilterTranslator = new(BaseTaskEsFields.Map);

    private static readonly ElasticSortTranslator SortTranslator = new(
        BaseTaskEsFields.Map,
        defaultSort: new EsSortSpec("taskCreatedAt", Descending: true),
        tieBreakerField: BaseTaskEsFields.TieBreakerField);

    // Kolejność atrybutów ma znaczenie: Paging -> Filtering -> Sorting.
    [Authorize] // HotChocolate.Authorization, nie Microsoft.AspNetCore.Authorization
    [UsePaging(IncludeTotalCount = true, DefaultPageSize = DefaultPageSize, MaxPageSize = MaxPageSize)]
    [UseFiltering(typeof(BaseTaskFilterInputType))]
    [UseSorting(typeof(BaseTaskSortInputType))]
    public async Task<Connection<BaseTaskDocument>> GetTasks(
        IResolverContext context,
        IFilterContext filterContext,
        ISortingContext sortingContext,
        ClaimsPrincipal user,
        [Service] IElasticClient elastic,
        [Service] ITaskPermissionQueryProvider permissions,
        [Service] ILogger<BaseTaskQueries> logger,
        CancellationToken ct)
    {
        // Sami obsługujemy where/order — middleware ma ich nie aplikować na wyniku.
        filterContext.Handled(false);
        sortingContext.Handled(false);

        // --- paginacja (Relay cursor -> search_after) ---
        var first = context.ArgumentValue<int?>("first");
        var last = context.ArgumentValue<int?>("last");
        var after = context.ArgumentValue<string?>("after");
        var before = context.ArgumentValue<string?>("before");

        if (first is not null && last is not null)
            throw Error("Use either 'first' or 'last', not both.", "PAGINATION_INVALID");
        if (after is not null && before is not null)
            throw Error("Use either 'after' or 'before', not both.", "PAGINATION_INVALID");

        var backward = last is not null || before is not null;
        var pageSize = Math.Clamp((backward ? last : first) ?? DefaultPageSize, 0, MaxPageSize);
        var cursor = backward ? before : after;

        // --- sortowanie ---
        var sortSpecs = SortTranslator.Translate(sortingContext.ToList());
        var fingerprint = ElasticSortTranslator.Fingerprint(sortSpecs);
        var searchAfter = cursor is null ? null : EsCursor.Decode(cursor, fingerprint);

        // --- filtr: uprawnienia (backend) AND filtr klienta ---
        var permissionQuery = await permissions.BuildAsync(user, ct);
        if (permissionQuery is null || ((IQueryContainer)permissionQuery).IsConditionless)
            throw new InvalidOperationException("Permission filter is empty — refusing to query.");

        var filters = new List<QueryContainer> { permissionQuery };
        var clientQuery = FilterTranslator.Translate(filterContext.ToDictionary());
        if (clientQuery is not null)
            filters.Add(clientQuery);

        var request = new SearchRequest<BaseTaskDocument>(BaseTaskEsFields.IndexName)
        {
            // Oba w kontekście filter -> AND. Klient nie "wyjdzie" poza uprawnienia,
            // nawet używając `or`, bo jego zapytanie jest rodzeństwem filtra uprawnień.
            Query = new BoolQuery { Filter = filters },
            Sort = ElasticSortTranslator.ToNest(sortSpecs, reverse: backward),
            SearchAfter = searchAfter,
            Size = pageSize + 1, // +1 żeby wiedzieć, czy jest następna strona
            TrackTotalHits = new TrackTotalHits(true)
        };

        var response = await elastic.SearchAsync<BaseTaskDocument>(request, ct);
        if (!response.IsValid)
        {
            logger.LogError("Elasticsearch task query failed: {Debug}", response.DebugInformation);
            throw Error("Unable to fetch tasks.", "TASKS_QUERY_FAILED");
        }

        var hits = response.Hits.ToList();
        var hasMore = hits.Count > pageSize;
        if (hasMore)
            hits.RemoveAt(hits.Count - 1);
        if (backward)
            hits.Reverse(); // przy paginacji wstecz ES zwrócił odwróconą kolejność

        var edges = hits
            .Select(h => new Edge<BaseTaskDocument>(h.Source, EsCursor.Encode(fingerprint, h.Sorts)))
            .ToList();

        var pageInfo = new ConnectionPageInfo(
            hasNextPage: backward ? cursor is not null : hasMore,
            hasPreviousPage: backward ? hasMore : cursor is not null,
            startCursor: edges.FirstOrDefault()?.Cursor,
            endCursor: edges.LastOrDefault()?.Cursor);

        return new Connection<BaseTaskDocument>(edges, pageInfo, (int)response.Total);
    }

    private static GraphQLException Error(string message, string code) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode(code).Build());
}
