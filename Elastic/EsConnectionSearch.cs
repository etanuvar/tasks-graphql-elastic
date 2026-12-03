using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HotChocolate.Types.Pagination;
using Microsoft.Extensions.Logging;
using Nest;
using Tasks.GraphQL.Elastic.Paging;

namespace Tasks.GraphQL.Elastic;

/// <summary>Dane z jednego wywołania resolvera, potrzebne do zbudowania zapytania.</summary>
/// <param name="BackendRequest">
/// SearchRequest z backendu (indeks + Query z uprawnieniami). Jego Query jest zawsze zachowane,
/// a Sort / SearchAfter / Size / From / TrackTotalHits są nadpisywane przez paginację GraphQL.
/// Powinien być nową instancją na każde wywołanie, bo jest modyfikowany.
/// </param>
/// <param name="Where">IFilterContext.ToDictionary()</param>
/// <param name="Order">ISortingContext.ToList()</param>
/// <param name="Paging">Argumenty Relay.</param>
public sealed record EsSearchInput<TDocument>(
    SearchRequest<TDocument> BackendRequest,
    object? Where,
    object? Order,
    CursorPagingArguments Paging)
    where TDocument : class;

/// <summary>
/// Generyczne wyszukiwanie w ES zwracające Relay-owe Connection:
/// request z backendu + where + order -> search_after -> Connection.
/// </summary>
public sealed class EsConnectionSearch(IElasticClient elastic, ILogger<EsConnectionSearch> logger)
{
    public async Task<Connection<TDocument>> ExecuteAsync<TDocument>(
        EsSearchDefinition<TDocument> definition,
        EsSearchInput<TDocument> input,
        CancellationToken ct)
        where TDocument : class
    {
        var sort = definition.Sort.Translate(input.Order);
        var sortFingerprint = ElasticSortTranslator.Fingerprint(sort);

        var request = input.BackendRequest;
        request.Query = EsQueries.Secured(request.Query, definition.Filter.Translate(input.Where));
        request.Sort = ElasticSortTranslator.ToNest(sort, reverse: input.Paging.IsBackward);
        request.SearchAfter = DecodeCursor(input.Paging, sortFingerprint);
        request.From = null;                       // search_after nie łączy się z from
        request.Size = input.Paging.PageSize + 1;  // +1: żeby wiedzieć, czy jest kolejna strona
        request.TrackTotalHits = true;

        var response = await SearchAsync(request, ct);

        return EsConnectionBuilder.Build(response.Hits, input.Paging, sortFingerprint, response.Total);
    }

    private static IList<object?>? DecodeCursor(CursorPagingArguments paging, string sortFingerprint) =>
        paging.Cursor is null ? null : EsCursor.Decode(paging.Cursor, sortFingerprint);

    private async Task<ISearchResponse<TDocument>> SearchAsync<TDocument>(
        SearchRequest<TDocument> request,
        CancellationToken ct)
        where TDocument : class
    {
        var response = await elastic.SearchAsync<TDocument>(request, ct);
        if (response.IsValid)
            return response;

        logger.LogError("Elasticsearch query for {Document} failed: {Debug}",
            typeof(TDocument).Name, response.DebugInformation);
        throw GraphQLErrors.Create("Unable to fetch data.", "SEARCH_FAILED");
    }
}
