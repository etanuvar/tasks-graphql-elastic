// Fragment Program.cs
using Tasks.GraphQL;
using Tasks.GraphQL.Elastic;

builder.Services
    .AddSingleton<EsConnectionSearch>()   // generyczne wyszukiwanie ES -> Connection
    .AddScoped<IBaseTaskSearchRequestFactory, /* Twoja implementacja */>();
    // IElasticClient (NEST) zarejestrowany jak dotychczas, jako singleton

builder.Services
    .AddGraphQLServer()
    .AddAuthorization()            // HotChocolate.AspNetCore.Authorization
    .AddQueryType()
    .AddTypeExtension<BaseTaskQueries>()
    .AddFiltering()                // generuje typy wejściowe; aplikację robi nasz translator
    .AddSorting();

// app.UseAuthentication(); app.UseAuthorization();
// app.MapGraphQL();

/* Przykładowe zapytanie:

query {
  tasks(
    first: 20
    where: {
      processingState: { in: [1, 2] }
      finishedAt: { eq: null }
      taskCreatedAt: { gte: "2026-11-01T00:00:00Z" }
      processName: { contains: "kredyt" }
      participants: { some: { eq: "jan.kowalski" } }
      slots: { s3: { numberValue: { gte: 10000 } }, s7: { boolValue: { eq: true } } }
      or: [{ priority: { gte: 3 } }, { handledBy: { eq: null } }]
    }
    order: [{ priority: DESC }, { taskCreatedAt: ASC }]
  ) {
    totalCount
    pageInfo { hasNextPage endCursor }
    nodes { id instanceId processName currentStepName state status priority taskCreatedAt }
  }
}

Do ES idzie:
bool.filter = [ <Query z backendowego SearchRequest>, bool.filter[ ... filtr klienta ... ] ]
sort = [priority desc, taskCreatedAt asc, id asc], size = 21
*/
