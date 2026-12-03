using System;
using System.Collections.Generic;

namespace Tasks.GraphQL.Elastic;

public enum EsFieldKind
{
    Keyword,
    Text,     // pole text z sub-polem keyword (np. "processName" + "processName.keyword")
    Number,
    Date,
    Boolean
}

/// <param name="Path">Ścieżka pola w indeksie ES.</param>
/// <param name="Kind">Typ pola w mappingu.</param>
/// <param name="KeywordPath">Dla Text: sub-pole keyword używane do eq/in/contains/sortowania.</param>
public sealed record EsField(string Path, EsFieldKind Kind, string? KeywordPath = null)
{
    /// <summary>Pole, na którym robimy term/terms/wildcard/prefix/sort.</summary>
    public string ExactPath => Kind == EsFieldKind.Text
        ? KeywordPath ?? throw new InvalidOperationException($"Field '{Path}' has no keyword sub-field.")
        : Path;
}

/// <summary>
/// Whitelista dla BaseTaskDocument: nazwa pola w GraphQL -> pole w ES.
/// Nazwy w ES zakładają domyślne camelCase z NEST.
///
/// ZAŁOŻENIA O MAPPINGU (sprawdź: GET {index}/_mapping):
///  - [ElasticTermsKeyword]      -> pole keyword
///  - [ElasticMatchTermKeyword]  -> text + sub-pole ".keyword"
///  - Guid                       -> keyword
///  - string bez atrybutu        -> mapping dynamiczny ES: text + ".keyword"
///  - short / int                -> liczba, DateTime -> date
///  - slots.sN.*                 -> mapping dynamiczny: stringValue text+keyword, dateValue date,
///                                  numberValue liczba (UWAGA: long vs float zależy od pierwszej
///                                  zaindeksowanej wartości!), boolValue boolean
/// Jeśli któreś pole jest zmapowane inaczej, zmień tylko jego wpis poniżej.
/// </summary>
public static class BaseTaskEsFields
{
    /// <summary>
    /// Indeks (lub alias). Można podać kilka indeksów po przecinku, np. aktywne i zamknięte
    /// zadania; search_after działa wtedy na całości, bo tie-breaker (Guid id) jest globalnie unikalny.
    /// </summary>
    public const string IndexName = "tasks";

    private static EsField Keyword(string path) => new(path, EsFieldKind.Keyword);
    private static EsField TextKw(string path) => new(path, EsFieldKind.Text, $"{path}.keyword");
    private static EsField Number(string path) => new(path, EsFieldKind.Number);
    private static EsField Date(string path) => new(path, EsFieldKind.Date);
    private static EsField Bool(string path) => new(path, EsFieldKind.Boolean);

    /// <summary>Liczba slotów w SlotsDefinition (S0..S20).</summary>
    public const int SlotCount = 21;

    public static readonly IReadOnlyDictionary<string, EsField> Map = BuildMap();

    private static Dictionary<string, EsField> BuildMap()
    {
        var map = new Dictionary<string, EsField>(StringComparer.Ordinal)
        {
            // Guid / Guid?
            ["id"]                 = Keyword("id"),
            ["instanceId"]         = Keyword("instanceId"),
            ["parentInstanceId"]   = Keyword("parentInstanceId"),
            ["processPartitionId"] = Keyword("processPartitionId"),

            // [ElasticMatchTermKeyword] – identyfikatory (w GraphQL tylko dokładne dopasowanie)
            ["processId"]          = TextKw("processId"),
            ["moduleId"]           = TextKw("moduleId"),
            ["handledBy"]          = TextKw("handledBy"),
            ["finishedBy"]         = TextKw("finishedBy"),

            // [ElasticMatchTermKeyword] – nazwy (w GraphQL także contains/startsWith)
            ["processName"]        = TextKw("processName"),
            ["moduleName"]         = TextKw("moduleName"),
            ["currentStepName"]    = TextKw("currentStepName"),
            ["handledByName"]      = TextKw("handledByName"),
            ["finishedByName"]     = TextKw("finishedByName"),

            // [ElasticTermsKeyword]
            ["workflowId"]         = Keyword("workflowId"),
            ["participants"]       = Keyword("participants"),   // tablica

            // string bez atrybutu (mapping dynamiczny)
            ["parentWorkflowId"]   = TextKw("parentWorkflowId"),
            ["keywords"]           = TextKw("keywords"),        // tablica

            // short / int
            ["state"]              = Number("state"),
            ["status"]             = Number("status"),
            ["processingState"]    = Number("processingState"),
            ["handledSource"]      = Number("handledSource"),
            ["priority"]           = Number("priority"),

            // DateTime / DateTime?
            ["taskCreatedAt"]      = Date("taskCreatedAt"),
            ["createdAt"]          = Date("createdAt"),
            ["updatedAt"]          = Date("updatedAt"),
            ["finishedAt"]         = Date("finishedAt"),

            // Celowo pominięte:
            //  entitled  – pole uprawnień, filtruje wyłącznie backend
            //  version   – techniczne (optimistic concurrency)
            //  coreDetails – tablica obiektów; bez mappingu "nested" warunki na key/value
            //                mieszałyby się między elementami
        };

        // Slots: SlotsDefinition.S0..S20 -> DataSlot { StringValue, DateValue, NumberValue, BoolValue }
        for (var i = 0; i < SlotCount; i++)
        {
            var slot = $"slots.s{i}";
            map[$"{slot}.stringValue"] = TextKw($"{slot}.stringValue");
            map[$"{slot}.dateValue"]   = Date($"{slot}.dateValue");
            map[$"{slot}.numberValue"] = Number($"{slot}.numberValue");
            map[$"{slot}.boolValue"]   = Bool($"{slot}.boolValue");
        }

        return map;
    }

    /// <summary>Unikalny klucz dokładany na końcu sortowania (wymagany przez search_after).</summary>
    public static string TieBreakerField => Map["id"].ExactPath;
}
