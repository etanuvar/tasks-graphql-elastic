using System;
using HotChocolate.Resolvers;

namespace Tasks.GraphQL.Elastic.Paging;

/// <summary>
/// Argumenty Relay (first/last/after/before) sprowadzone do jednej postaci:
/// rozmiar strony, kursor startowy i kierunek.
/// </summary>
public sealed record CursorPagingArguments(int PageSize, string? Cursor, bool IsBackward)
{
    public static CursorPagingArguments FromContext(IResolverContext context, int defaultPageSize, int maxPageSize)
    {
        var first = context.ArgumentValue<int?>("first");
        var last = context.ArgumentValue<int?>("last");
        var after = context.ArgumentValue<string?>("after");
        var before = context.ArgumentValue<string?>("before");

        if (first is not null && last is not null)
            throw GraphQLErrors.Create("Use either 'first' or 'last', not both.", "PAGINATION_INVALID");
        if (after is not null && before is not null)
            throw GraphQLErrors.Create("Use either 'after' or 'before', not both.", "PAGINATION_INVALID");

        var isBackward = last is not null || before is not null;
        var requested = (isBackward ? last : first) ?? defaultPageSize;

        return new CursorPagingArguments(
            PageSize: Math.Clamp(requested, 0, maxPageSize),
            Cursor: isBackward ? before : after,
            IsBackward: isBackward);
    }
}
