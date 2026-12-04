using System.Linq;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using HotChocolate.Execution;
using Microsoft.Extensions.DependencyInjection;
using Tasks.GraphQL.Elastic;

namespace Tasks.GraphQL.Tests.TestSupport;

/// <summary>
/// Schemat GraphQL skonfigurowany jak w Program.cs, ale bez hosta ASP.NET Core:
/// prawdziwy executor HotChocolate + udawany Elasticsearch + udawany backend uprawnień.
/// </summary>
public sealed class TasksSchema
{
    private TasksSchema(IRequestExecutor executor) => Executor = executor;

    public IRequestExecutor Executor { get; }

    public static async Task<TasksSchema> CreateAsync(FakeElastic elastic, FakeBackendSearch? backend = null)
    {
        var executor = await new ServiceCollection()
            .AddLogging()
            .AddAuthorization()                       // polityki ASP.NET Core dla [Authorize]
            .AddSingleton(elastic.Client)
            .AddSingleton<EsConnectionSearch>()
            .AddSingleton<IBaseTaskSearchRequestFactory>(backend ?? new FakeBackendSearch())
            .AddGraphQL()
            .AddAuthorization()                       // HotChocolate.AspNetCore.Authorization
            .AddQueryType()
            .AddTypeExtension<BaseTaskQueries>()
            .AddFiltering()
            .AddSorting()
            .BuildRequestExecutorAsync();

        return new TasksSchema(executor);
    }

    public async Task<GraphQLResult> ExecuteAsync(string query, ClaimsPrincipal? user = null)
    {
        var request = OperationRequestBuilder.New()
            .SetDocument(query)
            .SetGlobalState(nameof(ClaimsPrincipal), user ?? TestUsers.Authenticated())
            .Build();

        var result = await Executor.ExecuteAsync(request);
        return new GraphQLResult(JsonNode.Parse(result.ToJson())!);
    }
}

/// <summary>Wynik GraphQL jako JSON + skróty do błędów.</summary>
public sealed record GraphQLResult(JsonNode Json)
{
    public JsonNode? Data => Json["data"];

    public JsonArray Errors => Json["errors"]?.AsArray() ?? new JsonArray();

    public string?[] ErrorCodes => Errors
        .Select(e => e?["extensions"]?["code"]?.GetValue<string>())
        .ToArray();

    public JsonNode? Tasks => Data?["tasks"];
}

public static class TestUsers
{
    public static ClaimsPrincipal Authenticated(string id = FakeBackendSearch.UserId) =>
        new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, id) }, authenticationType: "Test"));

    public static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());
}
