using System.Collections.Generic;

namespace Tasks.GraphQL.Elastic;

/// <summary>
/// Whitelista pól danego typu dokumentu oraz zbudowane na jej podstawie translatory
/// filtrów i sortowania. Indeks pochodzi z SearchRequest backendu.
/// Jedna instancja (static readonly) na typ dokumentu.
/// </summary>
public sealed class EsSearchDefinition<TDocument> where TDocument : class
{
    public EsSearchDefinition(
        IReadOnlyDictionary<string, EsField> fields,
        EsSortSpec defaultSort,
        string tieBreakerField)
    {
        Filter = new ElasticFilterTranslator(fields);
        Sort = new ElasticSortTranslator(fields, defaultSort, tieBreakerField);
    }

    public ElasticFilterTranslator Filter { get; }
    public ElasticSortTranslator Sort { get; }
}
