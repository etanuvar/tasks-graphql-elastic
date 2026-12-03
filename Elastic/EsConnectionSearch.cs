using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HotChocolate.Types.Pagination;
using Microsoft.Extensions.Logging;
using Nest;
using Tasks.GraphQL.Elastic.Paging;

namespace Tasks.GraphQL.Elastic;

/// <summary>Dane z jednego wywołania resolvera, potrzebne do zbudowania zapytania.</summary>
/// <param name="PermissionFilter">Filtr uprawnień od backendu — zawsze dokładany.</param>
/// <param name="Where">IFilterContext.ToDictionary()</param>
/// <param name="Order">ISortingContext.ToList()</param>
/// <param name="Paging">Argumenty Relay.</param>
public sealed record EsSearchInput(
    QueryContainer PermissionFilter,
    object? Where,
    object? Order,
    CursorPagingArguments Paging);

/// <summary>
/// Generyczne wyszukiwanie w ES zwracające Relay-owe Connection:
/// where + order + uprawnienia -> SearchRequest -> search_after -> Connection.
/// </summary>
public sealed class EsConnectionSearch(IElasticClient elastic, ILogger<EsConnectionSearch> logger)
{
    public async Task<Connection<TDocument>> ExecuteAsync<TDocument>(
        EsSearchDefinition<TDocument> definition,
        EsSearchInput input,
        CancellationToken ct)
        where TDocument : class
    {
        var sort = definition.Sort.Translate(input.Order);
        var sortFingerprint = ElasticSortTranslator.Fingerprint(sort);

        var request = new SearchRequest<TDocument>(definition.IndexName)
        {
            Query = EsQueries.Secured(input.PermissionFilter, definition.Filter.Translate(input.Where)),
            Sort = ElasticSortTranslator.ToNest(sort, reverse: input.Paging.IsBackward),
            SearchAfter = DecodeCursor(input.Paging, sortFingerprint),
            Size = input.Paging.PageSize + 1, // +1: żeby wiedzieć, czy jest kolejna strona
            TrackTotalHits = new TrackTotalHits(true)
        };

        var response = await SearchAsync(request, definition.IndexName, ct);

        return EsConnectionBuilder.Build(response.Hits, input.Paging, sortFingerprint, response.Total);
    }

    private static IList<object?>? DecodeCursor(CursorPagingArguments paging, string sortFingerprint) =>
        paging.Cursor is null ? null : EsCursor.Decode(paging.Cursor, sortFingerprint);

    private async Task<ISearchResponse<TDocument>> SearchAsync<TDocument>(
        SearchRequest<TDocument> request,
        string indexName,
        CancellationToken ct)
        where TDocument : class
    {
        var response = await elastic.SearchAsync<TDocument>(request, ct);
        if (response.IsValid)
            return response;

        logger.LogError("Elasticsearch query on {Index} failed: {Debug}", indexName, response.DebugInformation);
        throw GraphQLErrors.Create("Unable to fetch data.", "SEARCH_FAILED");
    }
}
