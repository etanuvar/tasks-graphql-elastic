using System;
using System.Collections.Generic;
using Acme.Workflow.Tasks.Documents;
using Tasks.GraphQL.Elastic;
using static Tasks.GraphQL.Elastic.EsField;

namespace Tasks.GraphQL;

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
            ["processId"]          = TextWithKeyword("processId"),
            ["moduleId"]           = TextWithKeyword("moduleId"),
            ["handledBy"]          = TextWithKeyword("handledBy"),
            ["finishedBy"]         = TextWithKeyword("finishedBy"),

            // [ElasticMatchTermKeyword] – nazwy (w GraphQL także contains/startsWith)
            ["processName"]        = TextWithKeyword("processName"),
            ["moduleName"]         = TextWithKeyword("moduleName"),
            ["currentStepName"]    = TextWithKeyword("currentStepName"),
            ["handledByName"]      = TextWithKeyword("handledByName"),
            ["finishedByName"]     = TextWithKeyword("finishedByName"),

            // [ElasticTermsKeyword]
            ["workflowId"]         = Keyword("workflowId"),
            ["participants"]       = Keyword("participants"),   // tablica

            // string bez atrybutu (mapping dynamiczny)
            ["parentWorkflowId"]   = TextWithKeyword("parentWorkflowId"),
            ["keywords"]           = TextWithKeyword("keywords"),        // tablica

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
            map[$"{slot}.stringValue"] = TextWithKeyword($"{slot}.stringValue");
            map[$"{slot}.dateValue"]   = Date($"{slot}.dateValue");
            map[$"{slot}.numberValue"] = Number($"{slot}.numberValue");
            map[$"{slot}.boolValue"]   = Bool($"{slot}.boolValue");
        }

        return map;
    }

    /// <summary>Unikalny klucz dokładany na końcu sortowania (wymagany przez search_after).</summary>
    public static string TieBreakerField => Map["id"].ExactPath;

    /// <summary>Definicja wyszukiwania używana przez resolver. Musi być po Map (kolejność inicjalizacji).</summary>
    public static readonly EsSearchDefinition<BaseTaskDocument> Search = new(
        IndexName,
        Map,
        defaultSort: new EsSortSpec("taskCreatedAt", Descending: true),
        tieBreakerField: TieBreakerField);
}
