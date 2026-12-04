using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Acme.Workflow.Tasks.Documents;
using HotChocolate;
using HotChocolate.Authorization;
using HotChocolate.Data;
using HotChocolate.Data.Filters;
using HotChocolate.Data.Sorting;
using HotChocolate.Resolvers;
using HotChocolate.Types;
using HotChocolate.Types.Pagination;
using Tasks.GraphQL.Elastic;
using Tasks.GraphQL.Elastic.Paging;

namespace Tasks.GraphQL;

// Source generator HotChocolate (HotChocolate.Types.Analyzers): rejestrowane przez .AddTypes().
[QueryType]
public static partial class BaseTaskQueries
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    // Kolejność atrybutów ma znaczenie: Paging -> Filtering -> Sorting.
    [Authorize] // HotChocolate.Authorization, nie Microsoft.AspNetCore.Authorization
    [UsePaging(IncludeTotalCount = true, DefaultPageSize = DefaultPageSize, MaxPageSize = MaxPageSize)]
    [UseFiltering(typeof(BaseTaskFilterInputType))]
    [UseSorting(typeof(BaseTaskSortInputType))]
    public static async Task<Connection<BaseTaskDocument>> GetTasks(
        IResolverContext context,
        IFilterContext filter,
        ISortingContext sorting,
        ClaimsPrincipal user,
        [Service] EsConnectionSearch search,
        [Service] IBaseTaskSearchRequestFactory backendSearch,
        CancellationToken ct)
    {
        // where/order tłumaczymy sami na zapytanie ES — middleware ma ich nie aplikować.
        filter.Handled(false);
        sorting.Handled(false);

        var input = new EsSearchInput<BaseTaskDocument>(
            BackendRequest: await backendSearch.CreateAsync(user, ct),
            Where: filter.ToDictionary(),
            Order: sorting.ToList(),
            Paging: CursorPagingArguments.FromContext(context, DefaultPageSize, MaxPageSize));

        return await search.ExecuteAsync(BaseTaskEsFields.Search, input, ct);
    }
}
