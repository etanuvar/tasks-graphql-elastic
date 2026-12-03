using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HotChocolate.Types.Pagination;
using Nest;

namespace Tasks.GraphQL.Elastic.Paging;

/// <summary>Zamienia trafienia z ES na Relay-owe Connection (edges + pageInfo + totalCount).</summary>
internal static class EsConnectionBuilder
{
    public static Connection<TDocument> Build<TDocument>(
        IReadOnlyCollection<IHit<TDocument>> hits,
        CursorPagingArguments paging,
        string sortFingerprint,
        long totalCount)
        where TDocument : class
    {
        var (page, hasMore) = TakePage(hits, paging);

        var edges = page
            .Select(hit => new Edge<TDocument>(hit.Source, EsCursor.Encode(sortFingerprint, hit.Sorts)))
            .ToList();

        var total = (int)Math.Min(totalCount, int.MaxValue);

        return new Connection<TDocument>(
            edges,
            BuildPageInfo(edges, paging, hasMore),
            _ => ValueTask.FromResult(total));
    }

    /// <summary>
    /// ES dostał zapytanie o PageSize + 1 dokumentów: nadmiarowy oznacza, że jest kolejna strona.
    /// Przy paginacji wstecz ES zwraca odwróconą kolejność, więc ją przywracamy.
    /// </summary>
    private static (List<IHit<TDocument>> Page, bool HasMore) TakePage<TDocument>(
        IReadOnlyCollection<IHit<TDocument>> hits,
        CursorPagingArguments paging)
        where TDocument : class
    {
        var hasMore = hits.Count > paging.PageSize;
        var page = hits.Take(paging.PageSize).ToList();

        if (paging.IsBackward)
            page.Reverse();

        return (page, hasMore);
    }

    private static ConnectionPageInfo BuildPageInfo<TDocument>(
        IReadOnlyList<Edge<TDocument>> edges,
        CursorPagingArguments paging,
        bool hasMore)
    {
        // Skoro przyszedł kursor, to po jego "drugiej stronie" coś było.
        var cameFromCursor = paging.Cursor is not null;

        return new ConnectionPageInfo(
            hasNextPage: paging.IsBackward ? cameFromCursor : hasMore,
            hasPreviousPage: paging.IsBackward ? hasMore : cameFromCursor,
            startCursor: edges.Count > 0 ? edges[0].Cursor : null,
            endCursor: edges.Count > 0 ? edges[^1].Cursor : null);
    }
}
