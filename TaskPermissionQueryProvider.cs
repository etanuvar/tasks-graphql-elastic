using System.Collections.Generic;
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
/// Użytkownik widzi zadania, w których pole `entitled` (BaseTaskDocument.Entitled,
/// [ElasticTermsKeyword]) zawiera jego identyfikator albo którąś z jego grup/ról.
/// Zasada fail-closed: brak tożsamości = błąd, nigdy match_all.
/// </summary>
public sealed class TaskPermissionQueryProvider : ITaskPermissionQueryProvider
{
    private const string EntitledField = "entitled";

    public ValueTask<QueryContainer> BuildAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        // TODO: użyj tego claimu, którego wartości faktycznie trafiają do Entitled (login, SID, itp.)
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
        if (string.IsNullOrEmpty(userId))
            throw new GraphQLException(ErrorBuilder.New()
                .SetMessage("The current user is not authenticated.")
                .SetCode("AUTH_NOT_AUTHENTICATED")
                .Build());

        var principals = new List<string> { userId };

        // TODO: grupy/role w tym samym formacie, w jakim zapisywane są w Entitled
        principals.AddRange(user.FindAll(ClaimTypes.Role).Select(c => c.Value));

        // IsStrict = true: zapytanie "conditionless" rzuci wyjątek zamiast zostać po cichu
        // pominięte przez NEST (co oznaczałoby brak filtra uprawnień).
        QueryContainer query = new TermsQuery
        {
            Field = EntitledField,
            Terms = principals.Where(p => p.Length > 0).Distinct().ToList(),
            IsStrict = true
        };

        return ValueTask.FromResult(query);
    }
}
