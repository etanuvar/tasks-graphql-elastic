using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Elasticsearch.Net;
using Nest;
using Nest.JsonNetSerializer;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Tasks.GraphQL.Tests.TestSupport;

/// <summary>Trafienie zwracane przez udawany Elasticsearch.</summary>
/// <param name="Sort">Wartości "sort" z hita — z nich powstaje kursor.</param>
public sealed record FakeHit(Guid Id, string ProcessName, int Priority, DateTime TaskCreatedAt, object[] Sort);

/// <summary>
/// IElasticClient na InMemoryConnection: zawsze zwraca przygotowaną odpowiedź
/// i zapamiętuje body każdego wysłanego _search (do asercji na zapytaniu).
/// Dokumenty (_source) są (de)serializowane przez JsonNetSerializer, jak w aplikacji.
/// </summary>
public sealed class FakeElastic
{
    public const string Index = "basic_basetask";

    private readonly List<JToken> _searchRequests = new();

    private FakeElastic(object responseBody, int statusCode)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(responseBody));

        var settings = new ConnectionSettings(
                new SingleNodeConnectionPool(new Uri("http://localhost:9200")),
                new InMemoryConnection(bytes, statusCode),
                JsonNetSerializer.Default)
            .DisableDirectStreaming() // potrzebne, żeby RequestBodyInBytes było dostępne
            .OnRequestCompleted(call =>
            {
                if (call.Uri.AbsolutePath.EndsWith("/_search", StringComparison.Ordinal)
                    && call.RequestBodyInBytes is { Length: > 0 } body)
                {
                    _searchRequests.Add(JTokenParser.Parse(Encoding.UTF8.GetString(body)));
                }
            });

        Client = new ElasticClient(settings);
    }

    public IElasticClient Client { get; }

    /// <summary>Body wszystkich wysłanych zapytań _search, w kolejności.</summary>
    public IReadOnlyList<JToken> SearchRequests => _searchRequests;

    public JToken LastSearchRequest => _searchRequests[^1];

    public static FakeElastic WithHits(long total, params FakeHit[] hits) => new(SearchResponse(total, hits), 200);

    public static FakeElastic Empty() => WithHits(0);

    public static FakeElastic Failing(int statusCode = 400) => new(
        new
        {
            error = new { type = "search_phase_execution_exception", reason = "all shards failed" },
            status = statusCode
        },
        statusCode);

    private static object SearchResponse(long total, FakeHit[] hits) => new
    {
        took = 1,
        timed_out = false,
        _shards = new { total = 1, successful = 1, skipped = 0, failed = 0 },
        hits = new
        {
            total = new { value = total, relation = "eq" },
            max_score = (double?)null,
            hits = hits.Select(h => new
            {
                _index = Index,
                _id = h.Id.ToString(),
                _score = (double?)null,
                _source = new
                {
                    id = h.Id,
                    processName = h.ProcessName,
                    priority = h.Priority,
                    taskCreatedAt = h.TaskCreatedAt
                },
                sort = h.Sort
            })
        }
    };
}
