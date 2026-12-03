# tasks-graphql-elastic

HotChocolate GraphQL endpoint that lists tasks from Elasticsearch (NEST 7.x) with
`[UsePaging]`, `[UseFiltering]` and `[UseSorting]`, plus backend-enforced permission filters.

## How it works

- HotChocolate generates the `where` / `order` input types; the resolver calls
  `Handled(false)` on the filter/sorting contexts and translates the input itself
  (`ElasticFilterTranslator`, `ElasticSortTranslator`) into NEST queries.
- The final query is `bool.filter = [permissions, clientFilter]`, so a client `or`
  can never widen the result beyond what the user is allowed to see.
- Relay cursor paging is implemented with `search_after`; the cursor holds the hit's
  sort values plus a fingerprint of the sort order. A unique tie-breaker field is
  always appended to the sort.
- Permission queries use `IsStrict = true` and the resolver rejects a conditionless
  permission filter, because NEST silently drops conditionless queries.

## Files

`Elastic/` – generic, document-agnostic infrastructure

| File | Purpose |
|------|---------|
| `EsConnectionSearch.cs` | executes the search: where + order + permissions → `SearchRequest` → `Connection<T>` |
| `EsSearchDefinition.cs` | per-document config: index, field whitelist, filter/sort translators |
| `EsQueries.cs` | combines permission and client filters (with the conditionless guard) |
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
| `TaskPermissionQueryProvider.cs` | backend permission filter (`entitled` terms) |

`Program.Registration.cs` – DI / schema registration and a sample query.

To expose another document type: add a field map + `EsSearchDefinition<T>`, filter/sort input
types, and a resolver that calls `EsConnectionSearch.ExecuteAsync`.

Not compiled as-is: written against the HotChocolate 13–15 API surface; check the
`Connection<T>` constructor and `ToDictionary()` / `ToList()` shapes for your version.

## Model

The document model (`BaseTaskDocument`, `SlotsDefinition`, `DataSlot`) lives in a separate
package that is not part of this repository; `Acme.Workflow.*` namespaces are placeholders.
