using System;
using System.Collections.Generic;
using Nest;

namespace Tasks.GraphQL.Elastic;

internal static class EsQueries
{
    /// <summary>
    /// Filtr uprawnień AND filtr klienta, oba w kontekście filter.
    /// Klient nie "wyjdzie" poza uprawnienia nawet przez `or`, bo jego zapytanie
    /// jest rodzeństwem filtra uprawnień, a nie jego rodzicem.
    /// </summary>
    public static QueryContainer Secured(QueryContainer permissionFilter, QueryContainer? clientFilter)
    {
        EnsureNotConditionless(permissionFilter);

        var filters = new List<QueryContainer> { permissionFilter };
        if (clientFilter is not null)
            filters.Add(clientFilter);

        return new BoolQuery { Filter = filters };
    }

    /// <summary>
    /// NEST po cichu pomija zapytania "conditionless" — pusty filtr uprawnień
    /// oznaczałby dostęp do wszystkich dokumentów, więc odmawiamy wykonania zapytania.
    /// </summary>
    private static void EnsureNotConditionless(QueryContainer? permissionFilter)
    {
        if (permissionFilter is null || ((IQueryContainer)permissionFilter).IsConditionless)
            throw new InvalidOperationException("Permission filter is empty — refusing to query.");
    }
}
