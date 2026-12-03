using System.Collections.Generic;

namespace Tasks.GraphQL.Elastic;

/// <summary>
/// Wszystko, co trzeba wiedzieć, żeby przeszukiwać dany typ dokumentu:
/// indeks, whitelistę pól oraz translatory filtrów i sortowania zbudowane na jej podstawie.
/// Jedna instancja (static readonly) na typ dokumentu.
/// </summary>
public sealed class EsSearchDefinition<TDocument> where TDocument : class
{
    public EsSearchDefinition(
        string indexName,
        IReadOnlyDictionary<string, EsField> fields,
        EsSortSpec defaultSort,
        string tieBreakerField)
    {
        IndexName = indexName;
        Filter = new ElasticFilterTranslator(fields);
        Sort = new ElasticSortTranslator(fields, defaultSort, tieBreakerField);
    }

    public string IndexName { get; }
    public ElasticFilterTranslator Filter { get; }
    public ElasticSortTranslator Sort { get; }
}
