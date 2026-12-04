using HotChocolate.Execution.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tasks.GraphQL;

/// <summary>
/// Jedno miejsce konfiguracji schematu GraphQL dla zadań — używane przez Program.cs i przez testy,
/// żeby schemat w testach był dokładnie taki sam jak w aplikacji.
///
/// Ta klasa MUSI leżeć w projekcie API (tym z klasami [QueryType]): source generator tworzy
/// AddTypes() osobno dla każdego projektu, więc wywołane z projektu testowego dodałoby
/// typy z testów, a nie z API — i Query byłby pusty.
/// </summary>
public static class TasksGraphQLRegistration
{
    public static IRequestExecutorBuilder AddTasksSchema(this IRequestExecutorBuilder builder) =>
        builder
            .AddAuthorization()                 // HotChocolate.AspNetCore.Authorization
            .AddTypes()                         // wygenerowane: wszystkie [QueryType]/[ObjectType]/... z API
            .AddFiltering()
            .AddSorting();
}
