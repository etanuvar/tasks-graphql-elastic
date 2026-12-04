using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Elasticsearch.Net;
using Nest;

namespace Tasks.GraphQL.Tests.TestSupport;

/// <summary>Trafienie zwracane przez udawany Elasticsearch.</summary>
/// <param name="Sort">Wartości "sort" z hita — z nich powstaje kursor.</param>
public sealed record FakeHit(Guid Id, string ProcessName, int Priority, DateTime TaskCreatedAt, object[] Sort);

/// <summary>
/// IElasticClient na InMemoryConnection: zawsze zwraca przygotowaną odpowiedź
/// i zapamiętuje body każdego wysłanego _search (do asercji na zapytaniu).
/// </summary>
public sealed class FakeElastic
{
    public const string Index = "basic_basetask";

    private readonly List<JsonNode> _searchRequests = new();

    private FakeElastic(object responseBody, int statusCode)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(responseBody);

        var settings = new ConnectionSettings(
                new SingleNodeConnectionPool(new Uri("http://localhost:9200")),
                new InMemoryConnection(bytes, statusCode))
            .DisableDirectStreaming() // potrzebne, żeby RequestBodyInBytes było dostępne
            .OnRequestCompleted(call =>
            {
                if (call.Uri.AbsolutePath.EndsWith("/_search", StringComparison.Ordinal)
                    && call.RequestBodyInBytes is { Length: > 0 } body)
                {
                    _searchRequests.Add(JsonNode.Parse(body)!);
                }
            });

        Client = new ElasticClient(settings);
    }

    public IElasticClient Client { get; }

    /// <summary>Body wszystkich wysłanych zapytań _search, w kolejności.</summary>
    public IReadOnlyList<JsonNode> SearchRequests => _searchRequests;

    public JsonNode LastSearchRequest => _searchRequests[^1];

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
