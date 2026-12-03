using System;
using System.Collections.Generic;
using Nest;

namespace Tasks.GraphQL.Elastic;

internal static class EsQueries
{
    /// <summary>
    /// Zapytanie backendu (uprawnienia) AND filtr klienta, oba w kontekście filter.
    /// Klient nie "wyjdzie" poza uprawnienia nawet przez `or`, bo jego zapytanie
    /// jest rodzeństwem zapytania backendu, a nie jego rodzicem.
    /// </summary>
    public static QueryContainer Secured(QueryContainer? backendQuery, QueryContainer? clientFilter)
    {
        EnsureNotConditionless(backendQuery);

        if (clientFilter is null)
            return backendQuery!;

        return new BoolQuery { Filter = new List<QueryContainer> { backendQuery!, clientFilter } };
    }

    /// <summary>
    /// Fail-closed: brak zapytania z backendu albo zapytanie "conditionless" (które NEST
    /// po cichu pomija) oznaczałoby dostęp do wszystkich dokumentów, więc odmawiamy.
    /// Jeśli ktoś (np. admin) ma widzieć wszystko, backend musi zwrócić jawne MatchAllQuery.
    /// </summary>
    private static void EnsureNotConditionless(QueryContainer? backendQuery)
    {
        if (backendQuery is null || ((IQueryContainer)backendQuery).IsConditionless)
            throw new InvalidOperationException("Backend permission query is empty — refusing to query.");
    }
}
