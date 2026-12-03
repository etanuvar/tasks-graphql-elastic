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

| File | Purpose |
|------|---------|
| `BaseTaskQueries.cs` | `tasks` resolver over `BaseTaskDocument`: paging, query assembly, connection |
| `ElasticFilterTranslator.cs` | `where` → NEST `QueryContainer` |
| `ElasticSortTranslator.cs` | `order` → NEST sorts, sort fingerprint |
| `EsCursor.cs` | cursor encoding/decoding |
| `TaskPermissionQueryProvider.cs` | backend permission filter (`entitled` terms, claims-based) |
| `BaseTaskEsTypes.cs` | whitelisted filter/sort input types for `BaseTaskDocument` |
| `BaseTaskEsFields.cs` | GraphQL field → ES field map (+ mapping assumptions) |
| `InputMaps.cs` | normalizes HotChocolate filter/sort input trees |
| `Program.Registration.cs` | DI / schema registration and a sample query |

Not compiled as-is: written against the HotChocolate 13–15 API surface; check the
`Connection<T>` constructor and `ToDictionary()` / `ToList()` shapes for your version.

## Model

The document model (`BaseTaskDocument`, `SlotsDefinition`, `DataSlot`) lives in a separate
package that is not part of this repository; `Acme.Workflow.*` namespaces are placeholders.
