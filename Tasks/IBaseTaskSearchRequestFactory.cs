using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Acme.Workflow.Tasks.Documents;
using Nest;

namespace Tasks.GraphQL;

/// <summary>
/// Backendowe filtrowanie: zwraca SearchRequest z ustawionym indeksem i Query
/// zawierającym uprawnienia użytkownika. Podłącz tu istniejący serwis.
/// Wymagania:
///  - nowa instancja przy każdym wywołaniu (resolver ją modyfikuje),
///  - Query nigdy puste — użytkownik bez uprawnień: MatchNoneQuery,
///    użytkownik z dostępem do wszystkiego: jawne MatchAllQuery.
/// </summary>
public interface IBaseTaskSearchRequestFactory
{
    Task<SearchRequest<BaseTaskDocument>> CreateAsync(ClaimsPrincipal user, CancellationToken ct);
}
