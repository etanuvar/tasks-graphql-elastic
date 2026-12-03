using HotChocolate;

namespace Tasks.GraphQL.Elastic;

/// <summary>Jedno miejsce do tworzenia błędów GraphQL z kodem.</summary>
internal static class GraphQLErrors
{
    public static GraphQLException Create(string message, string code) =>
        new(ErrorBuilder.New().SetMessage(message).SetCode(code).Build());
}
