// Fragment Program.cs
using Tasks.GraphQL;
using Tasks.GraphQL.Elastic;

builder.Services
    .AddScoped<ITaskPermissionQueryProvider, TaskPermissionQueryProvider>();
    // IElasticClient (NEST) zarejestrowany jak dotychczas, jako singleton

builder.Services
    .AddGraphQLServer()
    .AddAuthorization()            // HotChocolate.AspNetCore.Authorization
    .AddQueryType()
    .AddTypeExtension<TaskQueries>()
    .AddFiltering()                // generuje typy wejściowe; aplikację robi nasz translator
    .AddSorting();

// app.UseAuthentication(); app.UseAuthorization();
// app.MapGraphQL();

/* Przykładowe zapytanie:

query {
  tasks(
    first: 20
    after: "eyJTIjoi..."
    where: {
      or: [{ status: { eq: "OPEN" } }, { priority: { gte: 3 } }]
      createdAt: { gte: "2026-11-01T00:00:00Z" }
      title: { contains: "raport" }
    }
    order: [{ dueDate: ASC }, { priority: DESC }]
  ) {
    totalCount
    pageInfo { hasNextPage endCursor }
    nodes { id title status priority dueDate }
  }
}

Do ES idzie:
bool.filter = [ <uprawnienia>, bool.filter[ bool.should[status=OPEN, priority>=3], createdAt>=..., wildcard title.keyword *raport* ] ]
sort = [dueDate asc, priority desc, id asc], size = 21, search_after = <z kursora>
*/
