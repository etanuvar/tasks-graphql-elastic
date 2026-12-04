using HotChocolate.Execution.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tasks.GraphQL;

/// <summary>
/// Jedno miejsce konfiguracji schematu GraphQL dla zadań — używane przez Program.cs i przez testy,
/// żeby schemat w testach był dokładnie taki sam jak w aplikacji.
/// </summary>
public static class TasksGraphQLRegistration
{
    public static IRequestExecutorBuilder AddTasksSchema(this IRequestExecutorBuilder builder) =>
        builder
            .AddAuthorization()                 // HotChocolate.AspNetCore.Authorization
            .AddQueryType()
            .AddTypeExtension<BaseTaskQueries>()
            // Jeśli resolvery są oznaczone [QueryType] (source generator), zamiast powyższych dwóch linii:
            // .AddTypes()
            .AddFiltering()
            .AddSorting();
}
