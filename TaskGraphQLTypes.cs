using HotChocolate.Data.Filters;
using HotChocolate.Data.Sorting;
using HotChocolate.Types;

namespace Tasks.GraphQL;

/// <summary>
/// Jawna whitelista pól i operacji dostępnych dla klienta.
/// Schema pokazuje tylko to, co translator faktycznie umie przetłumaczyć na ES.
/// Pola związane z uprawnieniami (np. OrganizationUnitId) celowo NIE są wystawione.
/// </summary>
public sealed class TaskFilterInputType : FilterInputType<TaskDocument>
{
    protected override void Configure(IFilterInputTypeDescriptor<TaskDocument> descriptor)
    {
        descriptor.BindFieldsExplicitly();

        descriptor.Field(t => t.Id).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.Status).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.AssigneeId).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.Title).Type<TextOperationFilterInputType>();

        // DateTime/int: domyślne operacje porównawcze (eq, neq, in, nin, gt, gte, lt, lte + negacje)
        descriptor.Field(t => t.Priority);
        descriptor.Field(t => t.CreatedAt);
        descriptor.Field(t => t.DueDate);
    }
}

/// <summary>Pola keyword: tylko dokładne dopasowania.</summary>
public sealed class KeywordOperationFilterInputType : StringOperationFilterInputType
{
    protected override void Configure(IFilterInputTypeDescriptor descriptor)
    {
        descriptor.Name("KeywordOperationFilterInput");
        descriptor.Operation(DefaultFilterOperations.Equals).Type<StringType>();
        descriptor.Operation(DefaultFilterOperations.NotEquals).Type<StringType>();
        descriptor.Operation(DefaultFilterOperations.In).Type<ListType<StringType>>();
        descriptor.Operation(DefaultFilterOperations.NotIn).Type<ListType<StringType>>();
    }
}

/// <summary>Pola tekstowe: dokładne + contains/startsWith (bez endsWith — wildcard z wiodącą * jest drogi).</summary>
public sealed class TextOperationFilterInputType : StringOperationFilterInputType
{
    protected override void Configure(IFilterInputTypeDescriptor descriptor)
    {
        descriptor.Name("TextOperationFilterInput");
        descriptor.Operation(DefaultFilterOperations.Equals).Type<StringType>();
        descriptor.Operation(DefaultFilterOperations.NotEquals).Type<StringType>();
        descriptor.Operation(DefaultFilterOperations.In).Type<ListType<StringType>>();
        descriptor.Operation(DefaultFilterOperations.Contains).Type<StringType>();
        descriptor.Operation(DefaultFilterOperations.StartsWith).Type<StringType>();
    }
}

public sealed class TaskSortInputType : SortInputType<TaskDocument>
{
    protected override void Configure(ISortInputTypeDescriptor<TaskDocument> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(t => t.CreatedAt);
        descriptor.Field(t => t.DueDate);
        descriptor.Field(t => t.Priority);
        descriptor.Field(t => t.Status);
        descriptor.Field(t => t.Title);   // sortuje po title.keyword
    }
}
