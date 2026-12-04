// Zmiana w BaseTasksQuery: GetTasks deleguje do SearchTasks, którą można wywołać z testów
// bez kontekstów HotChocolate (IResolverContext / IFilterContext / ISortingContext).

[ExtendObjectType(OperationTypeNames.Query)]
public static class BaseTasksQuery
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;

    [Authorize]
    [UsePaging(IncludeTotalCount = true, DefaultPageSize = DefaultPageSize, MaxPageSize = MaxPageSize)]
    [UseFiltering(typeof(BaseTaskFilterInputType))]
    [UseSorting(typeof(BaseTaskSortInputType))]
    public static async Task<Connection<BaseTaskDocument>> GetTasks(
        IResolverContext context,
        IFilterContext filter,
        ISortingContext sorting,
        [Required] BaseTaskQueryDto searchParams,
        [Service] EsConnectionSearch search,
        [Service] IBaseTasksElasticProvider baseTasksElasticProvider,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(sorting);

        filter.Handled(false);
        sorting.Handled(false);

        return await SearchTasks(
            searchParams,
            where: filter.ToDictionary(),
            order: sorting.ToList(),
            paging: CursorPagingArguments.FromContext(context, DefaultPageSize, MaxPageSize),
            search,
            baseTasksElasticProvider,
            ct);
    }

    /// <summary>
    /// Logika GetTasks bez warstwy GraphQL — używana przez resolver i przez testy.
    /// where / order w postaci jak z IFilterContext.ToDictionary() / ISortingContext.ToList().
    /// </summary>
    [GraphQLIgnore] // inaczej HotChocolate wystawiłby ją jako pole "searchTasks"
    public static async Task<Connection<BaseTaskDocument>> SearchTasks(
        BaseTaskQueryDto searchParams,
        object? where,
        object? order,
        CursorPagingArguments paging,
        EsConnectionSearch search,
        IBaseTasksElasticProvider baseTasksElasticProvider,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(searchParams);
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(baseTasksElasticProvider);

        var backendRequest = await baseTasksElasticProvider.CreateSearchRequest(
            GetBaseTasksList.Create(searchParams), ct);

        var input = new EsSearchInput<BaseTaskDocument>(backendRequest, where, order, paging);

        return await search.ExecuteAsync(BaseTaskEsFields.Search, input, ct);
    }
}
