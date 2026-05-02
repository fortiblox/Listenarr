# Import Lists

Import Lists let Listenarr ingest public book lists on a schedule and turn them into audiobooks in the library. This is the Listenarr equivalent of Readarr's *Settings → Import Lists*, adapted to Listenarr's conventions.

## High-level flow

```
  +-----------------+     +----------+     +-----------------+     +-------------+
  | IImportList     | --> | Filter   | --> | ASIN resolver   | --> | LibraryAdd  |
  | Provider        |     | profile  |     | (AudibleService)|     | Service     |
  +-----------------+     +----------+     +-----------------+     +-------------+
          |                    |                    |                    |
          |                    v                    v                    v
          |              (pre-resolve)         (post-resolve)        (library)
          |
          v
  +---------------------+
  | ImportListSyncLog   |  one row per sync run, per list
  +---------------------+
```

Every component is an interface in Listenarr's usual pattern: repositories in `listenarr.application/Repositories/`, EF impls in `listenarr.infrastructure/Repositories/`, service logic in `listenarr.api/Services/ImportLists/`, controllers in `listenarr.api/Controllers/`.

## Domain entities

All three live in `listenarr.domain/Models/`:

| Entity | Purpose |
|---|---|
| `ImportList` | One row per subscription. Carries provider discriminator, filter/quality-profile FKs, per-list cadence, and a `SettingsJson` bag (same convention as `DownloadClientConfiguration.Settings`). |
| `FilterProfile` | A reusable bundle of filtering rules — mirror of `goodreads_bridge/filters.py#FilterProfile`. All list-valued fields (`TitleExcludePatterns`, `AllowedLanguages`, …) are persisted as JSON text columns with `[NotMapped]` typed accessors. |
| `ImportListSyncLog` | One row per sync run. Written in two steps: `INSERT` at start (CompletedAt=null), `UPDATE` at completion with counters and optional `ErrorMessage`. |

The migration `20260423000000_AddImportLists.cs` (hand-written; no `.Designer.cs` — matches the precedent set by `20260318113000_AddMonitoredAuthors.cs`) creates all three tables with their indexes and a cascade FK `ImportListSyncLogs.ImportListId → ImportLists.Id`.

## The provider contract

`IImportListProvider` (in `listenarr.api/Services/ImportLists/`) is deliberately tiny:

```csharp
string ProviderType { get; }                // stable lookup key
string DisplayName { get; }                 // UI label
IReadOnlyList<ImportListSettingField> SettingsSchema { get; }  // feeds GET /importlist/schema
Task<ImportListTestResult> TestAsync(Dictionary<string, object> settings, CancellationToken ct);
IAsyncEnumerable<ImportListItem> FetchAsync(Dictionary<string, object> settings, CancellationToken ct);
```

Providers inherit `ImportListProviderBase<TSettings>` to get settings-bag binding via `System.Text.Json` (case-insensitive — accepts both PascalCase and camelCase keys from the UI).

### Adding a new provider

1. Drop a new class under `listenarr.api/Services/ImportLists/Providers/` inheriting `ImportListProviderBase<TMySettings>`. Implement `TestAsync` and `FetchInternalAsync`.
2. Pick a unique `ProviderType` string (kebab-case, e.g. `"mdblist"` or `"audible-wishlist"`). This is what gets persisted in `ImportList.ProviderType` and keys the sync service's provider lookup.
3. Register it explicitly in `AppServiceRegistrationExtensions.AddListenarrAppServices`:
   ```csharp
   services.AddScoped<IImportListProvider, MdblistImportListProvider>();
   ```
4. If the provider needs an HTTP client, register a named factory entry (see the `goodreads-list` registration next to the Goodreads provider — uses `IHttpClientFactory.CreateClient(name)` so the provider stays DI-friendly even though it's resolved through an `IEnumerable` collection).
5. Add tests under `tests/Listenarr.Api.Tests/ImportLists/` using `Moq.Protected` to stub `HttpMessageHandler` — see `GoodreadsListImportListProviderTests.cs`.

There is **no reflection** at registration time: every provider is an explicit scoped service. This is a deliberate match to Listenarr's `IDownloadClientAdapter` registration style.

## The filter profile model

Three evaluation stages, exactly like the validated Python bridge:

| Stage | Input | Fields |
|---|---|---|
| Pre-resolve | `ImportListItem` (title/author) | `SkipPartsAndSets`, `TitleExcludePatterns`, `AuthorExcludePatterns` |
| Cheap post-resolve | `ResolvedImportListItem` (+ ASIN) | `RequireAudibleAsin` |
| Deep | `AudibleBookMetadata` | `AllowAbridged`, `Min/MaxRuntimeHours`, `Min/MaxPublicationYear`, `AllowedLanguages`, `ExcludedPublishers`, `ExcludedNarrators`, `Excluded/IncludedGenres`, `MinAudibleRating` |

The sync service calls `FilterEvaluator.NeedsDeepMetadata(profile)` to decide whether to pay for the per-item Audible metadata fetch — if all deep-filter fields are at defaults, the fetch is skipped entirely.

Seeded profiles (see `FilterProfileSeeder.cs`, wired in `Program.cs` right after migrations):

* **`readarr-parity`** — `SkipPartsAndSets=true`, `RequireAudibleAsin=true`, everything else default. Matches Readarr's native defaults. Carries `SeedSlug="readarr-parity"`.
* **`audiobook-strict`** — adds `DeepFilterEnabled=true`, `AllowAbridged=false`, `MinRuntimeHours=1`, `AllowedLanguages=["eng"]`, `MinAudibleRating=3.5`, `MinAudibleNumRatings=50`, `MaxBooksPerSync=500`. Good default for English audiobook hoarders. Carries `SeedSlug="audiobook-strict"`.

The seeder is idempotent and rename-safe. Each seeded profile carries a stable `SeedSlug`; subsequent startups look up by slug, so renaming the profile's visible `Name` does NOT cause a re-seed. **Deletion, however, is not sticky** — a fully-deleted seeded profile IS re-created on the next startup, because the slug marks the identity but nothing records "this slug has been deleted." Operators who want a seed to "go away" should keep the row and empty its rules (set `SkipPartsAndSets=false`, `RequireAudibleAsin=false`, `DeepFilterEnabled=false`), which leaves it in place as a no-op.

## Sync orchestration

`ImportListSyncService.SyncListAsync` is the single entrypoint:

1. Open an `ImportListSyncLog` row (start timestamp only).
2. Resolve the provider by `ProviderType`.
3. Preload the whole library's ASINs into a `HashSet` — one query instead of N per-item dedupe round-trips.
4. For each fetched `ImportListItem`:
   1. Cheap filter (pre-resolve).
   2. Resolve ASIN (skip if provider already carried one).
   3. Cheap filter (post-resolve / RequireAudibleAsin).
   4. ASIN dedupe against the preloaded set.
   5. If the profile wants deep filtering and we have an ASIN → fetch full Audible metadata and re-evaluate.
   6. Hand off to `ILibraryAddService.AddToLibraryAsync`. LibraryAddService re-checks for duplicates (point lookup via `IAudiobookRepository.GetByAsinAsync`) so a mid-sync manual add is handled correctly.
5. Close out the sync log and update the `ImportList.LastSyncedAt` / `LastSuccessfulSyncAt` / `LastError` columns.

`ImportListSyncBackgroundService` (`BackgroundService`) sweeps every 10 minutes, picks up any list whose `LastSuccessfulSyncAt + SyncIntervalHours <= UtcNow`, and asks the sync service to run it. One scope per sweep — scoped services (repos, `ILibraryAddService`) are resolved cleanly.

Exception policy: any exception inside a sweep is caught, logged, and the sweep loop continues. The only exceptions that terminate the service are `OperationCanceledException` on the stopping token (clean shutdown), `OutOfMemoryException`, and `StackOverflowException`.

## REST surface

| Method | Path | Notes |
|---|---|---|
| GET | `/api/v1/importlist` | List all. Eagerly joins filter/quality-profile names for the UI. |
| GET | `/api/v1/importlist/{id}` | Single list. |
| POST | `/api/v1/importlist` | Create. |
| PUT | `/api/v1/importlist/{id}` | Update. **Preserves settings keys when the caller submits blank strings** — mirrors the password-masking behaviour `DownloadClient`/`Indexer` controllers use today. |
| DELETE | `/api/v1/importlist/{id}` | Delete. Sync logs cascade. |
| POST | `/api/v1/importlist/test` | Test an unsaved draft. |
| POST | `/api/v1/importlist/{id}/test` | Test a stored list. |
| POST | `/api/v1/importlist/{id}/sync` | Trigger a sync immediately. Runs synchronously inside the request pipeline. |
| GET | `/api/v1/importlist/{id}/logs` | Recent sync-log rows, newest first. |
| GET | `/api/v1/importlist/schema` | Enumerate registered providers + their settings schema. |

Filter profiles use a parallel controller:

| Method | Path |
|---|---|
| GET | `/api/v1/filterprofile` |
| GET | `/api/v1/filterprofile/{id}` |
| GET | `/api/v1/filterprofile/default` (returns `readarr-parity`) |
| POST | `/api/v1/filterprofile` |
| PUT | `/api/v1/filterprofile/{id}` |
| DELETE | `/api/v1/filterprofile/{id}` |

All mutating routes are covered by Listenarr's global antiforgery middleware; Import Lists are **not** on the bypass list (`indexer` / `system`) because they're user-facing, not third-party-client-facing.

## Operational notes

* **Goodreads rate-limiting:** Goodreads occasionally blocks data-center IPs on the iOS endpoint. The provider will silently fall back to HTML scraping when the XML endpoint returns 403/404 — so the same list ID works both ways. If HTML also 403s you'll see that in the sync log.
* **ASIN miss vs filter drop:** The sync log counters carefully distinguish `Missed` (profile required ASIN, resolver couldn't find one) from `Filtered` (profile actively dropped the item). Use this to tell "Audible doesn't carry these books" from "my filter is too strict."
* **Audible rating filter:** `MinAudibleRating` is evaluated against Audible's `product.rating.overall_distribution.average_rating`. The response group is already in `AudibleService.DefaultBookResponseGroups`, so the cost is zero. `MinAudibleNumRatings` (default 0) is a companion sample-size gate so a 5.0-average book with three ratings can't sneak past the bar — `audiobook-strict` sets it to 50 to match the Python bridge. **If Audible didn't return rating data** for a title (rare — new/pre-release) and the profile gates on rating, the item fails with reason `"no Audible rating data"` rather than silently passing. Same three-stage contract as the reference implementation.

* **Concurrent-sync guard:** A partial unique index on `ImportListSyncLogs (ImportListId) WHERE CompletedAt IS NULL` enforces at most one in-flight sync per list, regardless of how the sync was triggered (manual POST, background sweep). `IImportListSyncLogRepository.TryBeginSyncAsync` atomically opens the log — null return means another caller holds the lease. Manual triggers get a `409 Conflict`; the background sweeper logs-and-skips. Crashed-process recovery: a stale reaper runs before every sweep and closes out any open log older than six hours, marking it failed with a clear `ErrorMessage`.

* **Observability:** Every log call inside a sync run is enriched with `SyncRunId` / `ImportListId` / `ImportListName` / `Provider` / `SyncLogId` via `ILogger.BeginScope` — Serilog flows these through to log events automatically. Sync-log counter columns are also checkpointed every 25 processed items so a long run's progress is visible in real time rather than appearing only at completion.

* **Save-time validation:** Invalid user input is rejected at save-time, not silently dropped at sync-time. Regex patterns are compile-tested; unknown settings keys are rejected against the provider's `SettingsSchema`; `QualityProfileId`, `FilterProfileId`, and `RootFolderPath` must reference existing rows. All validation errors come back as `ValidationProblemDetails` (RFC 7807) with per-field error arrays.

* **Secret handling:** Provider schema fields can be marked `IsSecret=true`. On read, the controller replaces the stored value with the empty string in the response; on update, a blank submission for that key preserves the stored value. Round-tripping a masked form therefore never erases the credential.
