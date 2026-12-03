using HotChocolate.Data.Filters;
using HotChocolate.Data.Sorting;
using HotChocolate.Types;
using Acme.Workflow.Tasks.Documents;
using Acme.Workflow.Shared.Model;

namespace Tasks.GraphQL;

/// <summary>
/// Pola i operacje dostępne dla klienta w `where`. Musi być spójne z BaseTaskEsFields.Map.
/// Entitled, Version i CoreDetails celowo nie są wystawione.
/// </summary>
public sealed class BaseTaskFilterInputType : FilterInputType<BaseTaskDocument>
{
    protected override void Configure(IFilterInputTypeDescriptor<BaseTaskDocument> descriptor)
    {
        descriptor.BindFieldsExplicitly();

        // Guid / Guid?: eq, neq, in, nin
        descriptor.Field(t => t.Id).Type<UuidKeywordFilterInputType>();
        descriptor.Field(t => t.InstanceId).Type<UuidKeywordFilterInputType>();
        descriptor.Field(t => t.ParentInstanceId).Type<UuidKeywordFilterInputType>();
        descriptor.Field(t => t.ProcessPartitionId).Type<UuidKeywordFilterInputType>();

        // Identyfikatory tekstowe: tylko dokładne dopasowanie
        descriptor.Field(t => t.ProcessId).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.ModuleId).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.WorkflowId).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.ParentWorkflowId).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.HandledBy).Type<KeywordOperationFilterInputType>();
        descriptor.Field(t => t.FinishedBy).Type<KeywordOperationFilterInputType>();

        // Nazwy: dokładne + contains/startsWith
        descriptor.Field(t => t.ProcessName).Type<TextOperationFilterInputType>();
        descriptor.Field(t => t.ModuleName).Type<TextOperationFilterInputType>();
        descriptor.Field(t => t.CurrentStepName).Type<TextOperationFilterInputType>();
        descriptor.Field(t => t.HandledByName).Type<TextOperationFilterInputType>();
        descriptor.Field(t => t.FinishedByName).Type<TextOperationFilterInputType>();

        // short / int: domyślne operacje porównawcze (eq, neq, in, nin, gt, gte, lt, lte + negacje)
        descriptor.Field(t => t.State);
        descriptor.Field(t => t.Status);
        descriptor.Field(t => t.ProcessingState);
        descriptor.Field(t => t.HandledSource);
        descriptor.Field(t => t.Priority);

        // DateTime / DateTime?: domyślne operacje porównawcze; eq: null na FinishedAt = "niezakończone"
        descriptor.Field(t => t.TaskCreatedAt);
        descriptor.Field(t => t.CreatedAt);
        descriptor.Field(t => t.UpdatedAt);
        descriptor.Field(t => t.FinishedAt);

        // Tablice stringów: some / none / any
        descriptor.Field(t => t.Participants).Type<ListFilterInputType<KeywordOperationFilterInputType>>();
        descriptor.Field(t => t.Keywords).Type<ListFilterInputType<KeywordOperationFilterInputType>>();

        // Sloty: slots: { s3: { numberValue: { gte: 100 } } }
        descriptor.Field(t => t.Slots).Type<SlotsFilterInputType>();
    }
}

public sealed class SlotsFilterInputType : FilterInputType<SlotsDefinition>
{
    protected override void Configure(IFilterInputTypeDescriptor<SlotsDefinition> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(s => s.S0).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S1).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S2).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S3).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S4).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S5).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S6).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S7).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S8).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S9).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S10).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S11).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S12).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S13).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S14).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S15).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S16).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S17).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S18).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S19).Type<DataSlotFilterInputType>();
        descriptor.Field(s => s.S20).Type<DataSlotFilterInputType>();
    }
}

public sealed class DataSlotFilterInputType : FilterInputType<DataSlot>
{
    protected override void Configure(IFilterInputTypeDescriptor<DataSlot> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(d => d.StringValue).Type<TextOperationFilterInputType>();
        descriptor.Field(d => d.DateValue);    // porównania
        descriptor.Field(d => d.NumberValue);  // porównania (decimal)
        descriptor.Field(d => d.BoolValue);    // eq / neq
    }
}

/// <summary>Guid: tylko dopasowania dokładne (porównania gt/lt na Guidach nie mają sensu).</summary>
public sealed class UuidKeywordFilterInputType : UuidOperationFilterInputType
{
    protected override void Configure(IFilterInputTypeDescriptor descriptor)
    {
        descriptor.Name("UuidKeywordFilterInput");
        descriptor.Operation(DefaultFilterOperations.Equals).Type<UuidType>();
        descriptor.Operation(DefaultFilterOperations.NotEquals).Type<UuidType>();
        descriptor.Operation(DefaultFilterOperations.In).Type<ListType<UuidType>>();
        descriptor.Operation(DefaultFilterOperations.NotIn).Type<ListType<UuidType>>();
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

/// <summary>Pola dostępne w `order`. Tie-breaker (id) dokłada backend.</summary>
public sealed class BaseTaskSortInputType : SortInputType<BaseTaskDocument>
{
    protected override void Configure(ISortInputTypeDescriptor<BaseTaskDocument> descriptor)
    {
        descriptor.BindFieldsExplicitly();

        descriptor.Field(t => t.TaskCreatedAt);
        descriptor.Field(t => t.CreatedAt);
        descriptor.Field(t => t.UpdatedAt);
        descriptor.Field(t => t.FinishedAt);

        descriptor.Field(t => t.Priority);
        descriptor.Field(t => t.State);
        descriptor.Field(t => t.Status);
        descriptor.Field(t => t.ProcessingState);

        // sortowane po sub-polu .keyword
        descriptor.Field(t => t.ProcessName);
        descriptor.Field(t => t.ModuleName);
        descriptor.Field(t => t.CurrentStepName);
        descriptor.Field(t => t.HandledByName);

        // order: [{ slots: { s3: { numberValue: DESC } } }]
        descriptor.Field(t => t.Slots).Type<SlotsSortInputType>();
    }
}

public sealed class SlotsSortInputType : SortInputType<SlotsDefinition>
{
    protected override void Configure(ISortInputTypeDescriptor<SlotsDefinition> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(s => s.S0).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S1).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S2).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S3).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S4).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S5).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S6).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S7).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S8).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S9).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S10).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S11).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S12).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S13).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S14).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S15).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S16).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S17).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S18).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S19).Type<DataSlotSortInputType>();
        descriptor.Field(s => s.S20).Type<DataSlotSortInputType>();
    }
}

public sealed class DataSlotSortInputType : SortInputType<DataSlot>
{
    protected override void Configure(ISortInputTypeDescriptor<DataSlot> descriptor)
    {
        descriptor.BindFieldsExplicitly();
        descriptor.Field(d => d.StringValue);  // po .keyword
        descriptor.Field(d => d.DateValue);
        descriptor.Field(d => d.NumberValue);
        descriptor.Field(d => d.BoolValue);
    }
}
