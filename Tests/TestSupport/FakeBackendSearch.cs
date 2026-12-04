using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Acme.Workflow.Tasks.Documents;
using Nest;

namespace Tasks.GraphQL.Tests.TestSupport;

/// <summary>
/// Zastępuje backendowe filtrowanie: zwraca SearchRequest z indeksem i zapytaniem uprawnień.
/// Jeśli w projekcie wywołujesz własny serwis zamiast IBaseTaskSearchRequestFactory,
/// zaimplementuj tu jego interfejs.
/// </summary>
public sealed class FakeBackendSearch : IBaseTaskSearchRequestFactory
{
    public const string UserId = "user-1";

    /// <summary>Zapytanie uprawnień zwracane przez "backend". Domyślnie: participants.keyword = UserId.</summary>
    public Func<ClaimsPrincipal, QueryContainer?> Query { get; set; } =
        _ => new TermsQuery { Field = "participants.keyword", Terms = new[] { UserId } };

    public Task<SearchRequest<BaseTaskDocument>> CreateAsync(ClaimsPrincipal user, CancellationToken ct) =>
        Task.FromResult(new SearchRequest<BaseTaskDocument>(FakeElastic.Index) { Query = Query(user) });
}
