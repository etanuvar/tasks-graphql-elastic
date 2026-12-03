using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using HotChocolate;
using Nest;

namespace Tasks.GraphQL.Elastic;

/// <summary>Filtr uprawnień dokładany przez backend do KAŻDEGO zapytania o zadania.</summary>
public interface ITaskPermissionQueryProvider
{
    ValueTask<QueryContainer> BuildAsync(ClaimsPrincipal user, CancellationToken ct);
}

/// <summary>
/// Przykład: użytkownik widzi zadania przypisane do siebie LUB z jednostek, do których należy.
/// Zasada: fail-closed — brak danych o uprawnieniach = match_none, nigdy match_all.
/// </summary>
public sealed class TaskPermissionQueryProvider : ITaskPermissionQueryProvider
{
    public ValueTask<QueryContainer> BuildAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId))
            throw new GraphQLException(ErrorBuilder.New()
                .SetMessage("The current user is not authenticated.")
                .SetCode("AUTH_NOT_AUTHENTICATED")
                .Build());

        var units = user.FindAll("org_unit").Select(c => c.Value).Where(v => v.Length > 0).ToList();

        // IsStrict = true: jeśli zapytanie okaże się "conditionless", NEST rzuci wyjątek
        // zamiast po cichu je pominąć (co oznaczałoby brak filtra uprawnień!).
        var should = new System.Collections.Generic.List<QueryContainer>
        {
            new TermQuery { Field = "assigneeId", Value = userId, IsStrict = true }
        };

        if (units.Count > 0)
            should.Add(new TermsQuery { Field = "organizationUnitId", Terms = units, IsStrict = true });

        QueryContainer query = new BoolQuery { Should = should, MinimumShouldMatch = 1, IsStrict = true };
        return ValueTask.FromResult(query);
    }
}
