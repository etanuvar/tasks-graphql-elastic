# tasks-graphql-elastic

HotChocolate GraphQL endpoint that lists tasks from Elasticsearch (NEST 7.x) with
`[UsePaging]`, `[UseFiltering]` and `[UseSorting]`, plus backend-enforced permission filters.

## How it works

- HotChocolate generates the `where` / `order` input types; the resolver calls
  `Handled(false)` on the filter/sorting contexts and translates the input itself
  (`ElasticFilterTranslator`, `ElasticSortTranslator`) into NEST queries.
- The backend supplies a `SearchRequest` (index + permission query); the final query is `bool.filter = [backendQuery, clientFilter]`, so a client `or`
  can never widen the result beyond what the user is allowed to see.
- Relay cursor paging is implemented with `search_after`; the cursor holds the hit's
  sort values plus a fingerprint of the sort order. A unique tie-breaker field is
  always appended to the sort.
- A missing or conditionless backend query is rejected, because NEST silently drops
  conditionless queries.

## Files

`Elastic/` – generic, document-agnostic infrastructure

| File | Purpose |
|------|---------|
| `EsConnectionSearch.cs` | takes the backend `SearchRequest`, adds where + order + paging → `Connection<T>` |
| `EsSearchDefinition.cs` | per-document config: field whitelist, filter/sort translators |
| `EsQueries.cs` | combines the backend query with the client filter (with the conditionless guard) |
| `ElasticFilterTranslator.cs` | `where` → NEST `QueryContainer` |
| `ElasticSortTranslator.cs` | `order` → NEST sorts, sort fingerprint |
| `EsField.cs` | ES field description and factory helpers |
| `InputMaps.cs` | normalizes HotChocolate filter/sort input trees |
| `GraphQLErrors.cs` | GraphQL errors with codes |
| `Paging/CursorPagingArguments.cs` | first/last/after/before → page size, cursor, direction |
| `Paging/EsConnectionBuilder.cs` | hits → edges + pageInfo + totalCount |
| `Paging/EsCursor.cs` | cursor encoding/decoding (`search_after` values) |

`Tasks/` – `BaseTaskDocument` specifics

| File | Purpose |
|------|---------|
| `BaseTaskQueries.cs` | thin `tasks` resolver |
| `BaseTaskEsFields.cs` | GraphQL field → ES field map, mapping assumptions, search definition |
| `BaseTaskEsTypes.cs` | whitelisted filter/sort input types |
| `IBaseTaskSearchRequestFactory.cs` | contract for the backend `SearchRequest` (index + permission query) |

`Program.Registration.cs` – DI / schema registration and a sample query.

To expose another document type: add a field map + `EsSearchDefinition<T>`, filter/sort input
types, and a resolver that calls `EsConnectionSearch.ExecuteAsync`.

## Tests

`Tests/` – NUnit + FluentAssertions

- `BaseTaskQueriesTests` – runs the `tasks` query through a real HotChocolate executor against a
  NEST client on `InMemoryConnection`; asserts on the JSON sent to Elasticsearch and on the GraphQL result
  (permission query always applied, filters, sorting, cursors, backward paging, error cases).
- `ElasticFilterTranslatorTests`, `ElasticSortTranslatorTests` – unit tests of the translators.

Test project packages: `NUnit`, `NUnit3TestAdapter`, `Microsoft.NET.Test.Sdk`, `FluentAssertions`,
`HotChocolate.AspNetCore.Authorization`, `HotChocolate.Data` (same version as the API), `NEST`,
`NEST.JsonNetSerializer`, `Newtonsoft.Json`. JSON in tests and in the cursor is handled with Newtonsoft.Json.

## Integration/

Variant used in the host project, where the backend `SearchRequest` comes from
`IBaseTasksElasticProvider` driven by `BaseTaskQueryDto` (list type, search term):

- `BaseTasksQuery.cs` – resolver whose logic lives in `SearchTasks` (`[GraphQLIgnore]`), callable without
  HotChocolate contexts; `GetTasks` only collects `where` / `order` / paging and delegates.
- `BaseTaskSearchTests.cs` – NUnit integration tests calling `BaseTasksQuery.SearchTasks` on the host's
  `ApiTestBase` / `TestApp` (real DI and Elasticsearch): paging, cursors, sorting, filtering, permissions.
  Data-dependent tests use `Assume` and end as Inconclusive when there is not enough data.

These files depend on types from the host project and are not meant to compile on their own.

Not compiled as-is: written against the HotChocolate 13–15 API surface; check the
`Connection<T>` constructor and `ToDictionary()` / `ToList()` shapes for your version.

## Model

The document model (`BaseTaskDocument`, `SlotsDefinition`, `DataSlot`) lives in a separate
package that is not part of this repository; `Acme.Workflow.*` namespaces are placeholders.
