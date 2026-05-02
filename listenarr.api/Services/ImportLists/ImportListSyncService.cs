/*
 * Listenarr - Audiobook Management System
 * Copyright (C) 2024-2026 Listenarr Contributors
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU Affero General Public License as published
 * by the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
 * GNU Affero General Public License for more details.
 *
 * You should have received a copy of the GNU Affero General Public License
 * along with this program. If not, see <https://www.gnu.org/licenses/>.
 */
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;

namespace Listenarr.Api.Services.ImportLists
{
    /// <inheritdoc cref="IImportListSyncService"/>
    public sealed class ImportListSyncService : IImportListSyncService
    {
        private readonly IImportListRepository _lists;
        private readonly IFilterProfileRepository _filterProfiles;
        private readonly IImportListSyncLogRepository _syncLogs;
        private readonly IAudiobookRepository _audiobooks;
        private readonly ILibraryAddService _libraryAddService;
        private readonly AudibleService _audibleService;
        private readonly IEnumerable<IImportListProvider> _providers;
        private readonly ILogger<ImportListSyncService> _logger;

        public ImportListSyncService(
            IImportListRepository lists,
            IFilterProfileRepository filterProfiles,
            IImportListSyncLogRepository syncLogs,
            IAudiobookRepository audiobooks,
            ILibraryAddService libraryAddService,
            AudibleService audibleService,
            IEnumerable<IImportListProvider> providers,
            ILogger<ImportListSyncService> logger)
        {
            _lists = lists ?? throw new ArgumentNullException(nameof(lists));
            _filterProfiles = filterProfiles ?? throw new ArgumentNullException(nameof(filterProfiles));
            _syncLogs = syncLogs ?? throw new ArgumentNullException(nameof(syncLogs));
            _audiobooks = audiobooks ?? throw new ArgumentNullException(nameof(audiobooks));
            _libraryAddService = libraryAddService ?? throw new ArgumentNullException(nameof(libraryAddService));
            _audibleService = audibleService ?? throw new ArgumentNullException(nameof(audibleService));
            _providers = providers ?? throw new ArgumentNullException(nameof(providers));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <inheritdoc/>
        public async Task<ImportListSyncResult> SyncListAsync(int importListId, CancellationToken ct = default)
        {
            var list = await _lists.GetByIdAsync(importListId, ct).ConfigureAwait(false);
            if (list == null)
            {
                return new ImportListSyncResult
                {
                    Succeeded = false,
                    ErrorMessage = $"Import list {importListId} not found."
                };
            }

            // Atomic single-flight: the repository uses a partial unique index to guarantee at
            // most one open sync-log row per list. A null return means another caller already
            // holds the lease — surface as a typed exception so the controller can return 409
            // and the background sweeper can log-and-skip.
            var log = await _syncLogs.TryBeginSyncAsync(list.Id, ct).ConfigureAwait(false);
            if (log == null)
            {
                var open = await _syncLogs.GetOpenForListAsync(list.Id, ct).ConfigureAwait(false);
                throw new ImportListSyncAlreadyRunningException(list.Id, open?.StartedAt ?? DateTime.UtcNow);
            }

            return await RunWithLogAsync(list, log, ct).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public async Task<int> SyncDueListsAsync(CancellationToken ct = default)
        {
            var due = await _lists.GetDueForSyncAsync(DateTime.UtcNow, ct).ConfigureAwait(false);
            if (due.Count == 0)
            {
                return 0;
            }

            var successes = 0;
            foreach (var list in due)
            {
                ct.ThrowIfCancellationRequested();

                var log = await _syncLogs.TryBeginSyncAsync(list.Id, ct).ConfigureAwait(false);
                if (log == null)
                {
                    // Another sync is already in flight for this list — either a manual trigger
                    // or a still-running previous sweep. Skip this iteration; we'll pick the
                    // list up again on the next sweep.
                    _logger.LogInformation(
                        "Import list {Id} ({Name}) skipped: another sync is already in flight",
                        list.Id, list.Name);
                    continue;
                }

                var result = await RunWithLogAsync(list, log, ct).ConfigureAwait(false);
                if (result.Succeeded)
                {
                    successes++;
                }
            }

            return successes;
        }

        /// <summary>
        /// Runs a sync against an already-opened <see cref="ImportListSyncLog"/> row. The caller
        /// is responsible for atomically opening the log via
        /// <see cref="IImportListSyncLogRepository.TryBeginSyncAsync"/> so the single-flight
        /// invariant holds.
        /// </summary>
        private async Task<ImportListSyncResult> RunWithLogAsync(ImportList list, ImportListSyncLog log, CancellationToken ct)
        {
            // Scope all logs inside this sync under a correlation id. Serilog (via
            // Serilog.AspNetCore) flows BeginScope state into the emitted event's properties,
            // so operators can group every log from one run.
            using var loggerScope = _logger.BeginScope(new Dictionary<string, object>
            {
                ["SyncRunId"] = Guid.NewGuid().ToString("N"),
                ["ImportListId"] = list.Id,
                ["ImportListName"] = list.Name,
                ["Provider"] = list.ProviderType,
                ["SyncLogId"] = log.Id
            });

            var result = new ImportListSyncResult
            {
                SyncLogId = log.Id
            };

            // Resolve provider. Missing provider is a configuration error the user can fix; we
            // surface it and return rather than throwing so the background sweep keeps going.
            var provider = _providers.FirstOrDefault(p =>
                string.Equals(p.ProviderType, list.ProviderType, StringComparison.OrdinalIgnoreCase));
            if (provider == null)
            {
                var message = $"No provider registered for type '{list.ProviderType}'.";
                _logger.LogError("Import list {Id} ({Name}) has unknown provider {Provider}",
                    list.Id, list.Name, list.ProviderType);
                await FinaliseSyncAsync(list, log, result, succeeded: false, error: message, ct)
                    .ConfigureAwait(false);
                return result;
            }

            CompiledFilterProfile? compiledFilter = null;
            var needsDeep = false;
            if (list.FilterProfileId is int fpid)
            {
                var filter = await _filterProfiles.GetByIdAsync(fpid, ct).ConfigureAwait(false);
                if (filter != null)
                {
                    compiledFilter = new CompiledFilterProfile(filter);
                    needsDeep = FilterEvaluator.NeedsDeepMetadata(filter);
                }
                else
                {
                    _logger.LogWarning(
                        "Import list {Id} ({Name}) references filter profile {Fpid} which does not exist; proceeding without filter",
                        list.Id, list.Name, fpid);
                }
            }

            // Cache the whole library once per sync; the scale (10s of thousands of rows) is a
            // tolerable read relative to the N HTTP calls we'd otherwise need to dedupe an item.
            List<Audiobook> existingLibrary;
            try
            {
                existingLibrary = await _audiobooks.GetAllAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to load existing library during sync of list {Id}", list.Id);
                await FinaliseSyncAsync(list, log, result, succeeded: false, error: $"Preload failed: {ex.Message}", ct)
                    .ConfigureAwait(false);
                return result;
            }

            var existingAsins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var audiobook in existingLibrary)
            {
                var asin = NormalizeAsinForComparison(audiobook.Asin);
                if (!string.IsNullOrEmpty(asin))
                {
                    existingAsins.Add(asin);
                }
            }

            try
            {
                // Per-item cap: the filter profile's MaxBooksPerSync, or unlimited.
                var addCap = compiledFilter?.Profile.MaxBooksPerSync ?? 0;

                // Checkpoint every N processed items so the sync-log row reflects real-time
                // progress. A mid-sync crash then leaves an accurate record of what was handled
                // before the reaper marks the row failed.
                const int CheckpointEveryNItems = 25;
                var sinceLastCheckpoint = 0;

                await foreach (var item in provider.FetchAsync(list.Settings, ct).WithCancellation(ct).ConfigureAwait(false))
                {
                    ct.ThrowIfCancellationRequested();
                    result.Fetched++;
                    sinceLastCheckpoint++;

                    // Stage 1: cheap pre-resolve filter.
                    if (compiledFilter != null)
                    {
                        var pre = FilterEvaluator.CheckPreResolve(item, compiledFilter);
                        if (!pre.Passed)
                        {
                            result.Filtered++;
                            _logger.LogDebug("Filter(pre) dropped '{Title}': {Reason}", item.Title, pre.Reason);
                            continue;
                        }
                    }

                    // Stage 2: resolve ASIN. A provider may already carry one; otherwise search Audible.
                    var resolved = await ResolveAsync(item, ct).ConfigureAwait(false);

                    // Stage 3: cheap post-resolve filter (RequireAudibleAsin).
                    if (compiledFilter != null)
                    {
                        var cheap = FilterEvaluator.CheckPostResolveCheap(resolved, compiledFilter);
                        if (!cheap.Passed)
                        {
                            // Distinguish "profile forbade ASIN-less adds" (Filtered) from "we
                            // genuinely couldn't find an ASIN" (Missed) via the profile flag.
                            if (compiledFilter.Profile.RequireAudibleAsin && string.IsNullOrWhiteSpace(resolved.Asin))
                            {
                                result.Missed++;
                            }
                            else
                            {
                                result.Filtered++;
                            }

                            _logger.LogDebug("Filter(cheap) dropped '{Title}': {Reason}", item.Title, cheap.Reason);
                            continue;
                        }
                    }
                    else if (string.IsNullOrWhiteSpace(resolved.Asin))
                    {
                        // No filter at all — still count as Missed if we couldn't resolve; the
                        // add-service pathway without an ASIN produces thin metadata and is rare.
                        result.Missed++;
                        continue;
                    }

                    // Stage 4: pre-dedup via library snapshot (prevents superfluous service calls).
                    var normalizedAsin = NormalizeAsinForComparison(resolved.Asin);
                    if (!string.IsNullOrEmpty(normalizedAsin) && existingAsins.Contains(normalizedAsin))
                    {
                        result.Exists++;
                        continue;
                    }

                    // Stage 5: optional deep filter (one extra metadata fetch per item).
                    if (compiledFilter != null && needsDeep && !string.IsNullOrWhiteSpace(resolved.Asin))
                    {
                        var meta = await FetchAudibleMetadataAsync(resolved.Asin!, ct).ConfigureAwait(false);
                        if (meta != null)
                        {
                            var deep = FilterEvaluator.CheckDeep(meta, compiledFilter);
                            if (!deep.Passed)
                            {
                                result.Filtered++;
                                _logger.LogDebug("Filter(deep) dropped '{Title}': {Reason}", item.Title, deep.Reason);
                                continue;
                            }
                        }
                    }

                    // Stage 6: add. LibraryAddService performs its own point-dedup so a late
                    // collision (e.g. user added the same book manually mid-sync) is handled.
                    var addOutcome = await TryAddAsync(list, item, resolved, ct).ConfigureAwait(false);
                    switch (addOutcome)
                    {
                        case AddOutcome.Added:
                            result.Added++;
                            if (!string.IsNullOrEmpty(normalizedAsin))
                            {
                                existingAsins.Add(normalizedAsin);
                            }
                            break;
                        case AddOutcome.AlreadyExists:
                            result.Exists++;
                            if (!string.IsNullOrEmpty(normalizedAsin))
                            {
                                existingAsins.Add(normalizedAsin);
                            }
                            break;
                        case AddOutcome.Failed:
                            result.Failed++;
                            break;
                    }

                    if (addCap > 0 && result.Added >= addCap)
                    {
                        _logger.LogInformation(
                            "Import list {Id} hit MaxBooksPerSync={Cap}; stopping this run",
                            list.Id, addCap);
                        break;
                    }

                    if (sinceLastCheckpoint >= CheckpointEveryNItems)
                    {
                        await CheckpointCountersAsync(log, result, ct).ConfigureAwait(false);
                        sinceLastCheckpoint = 0;
                    }
                }

                await FinaliseSyncAsync(list, log, result, succeeded: true, error: null, ct).ConfigureAwait(false);
                return result;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Cancellation during sync is NOT an error; persist what we have and re-throw.
                await FinaliseSyncAsync(list, log, result, succeeded: false, error: "Sync cancelled.", ct: CancellationToken.None)
                    .ConfigureAwait(false);
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Import list {Id} ({Name}) sync failed", list.Id, list.Name);
                await FinaliseSyncAsync(list, log, result, succeeded: false, error: ex.Message, ct)
                    .ConfigureAwait(false);
                return result;
            }
        }

        // -----------------------------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------------------------

        private async Task<ResolvedImportListItem> ResolveAsync(ImportListItem item, CancellationToken ct)
        {
            var resolved = new ResolvedImportListItem { Source = item };

            // Provider already gave us an ASIN — great, skip the lookup.
            if (!string.IsNullOrWhiteSpace(item.Asin))
            {
                resolved.Asin = NormalizeAsinForComparison(item.Asin);
                return resolved;
            }

            // Try a title+author Audible search. Intentionally conservative: we only accept the
            // first result when its title is a strong match for the source title.
            try
            {
                var query = await _audibleService
                    .SearchByTitleAndAuthorAsync(item.Title ?? string.Empty, item.Author ?? string.Empty, page: 1, limit: 10)
                    .ConfigureAwait(false);

                var best = query?.Results?.FirstOrDefault();
                if (best != null && !string.IsNullOrWhiteSpace(best.Asin) && TitlesLooselyMatch(item.Title, best.Title))
                {
                    resolved.Asin = NormalizeAsinForComparison(best.Asin);
                    resolved.SearchResult = best;
                    return resolved;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogDebug(ex, "Audible resolve failed for '{Title}' by '{Author}'", item.Title, item.Author);
            }

            return resolved;
        }

        private async Task<AudibleBookMetadata?> FetchAudibleMetadataAsync(string asin, CancellationToken ct)
        {
            try
            {
                var response = await _audibleService.GetBookMetadataAsync(asin).ConfigureAwait(false);
                if (response == null)
                {
                    return null;
                }

                // AudibleBookResponse is morally equivalent to AudibleBookMetadata — most
                // deployments expose the same shape. The filter only reads a subset of fields;
                // fall through to a reflection-free mapping below.
                return MapToMetadata(response);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogDebug(ex, "Failed to fetch Audible metadata for {Asin}", asin);
                return null;
            }
        }

        private static AudibleBookMetadata MapToMetadata(AudibleBookResponse response)
        {
            return new AudibleBookMetadata
            {
                Asin = response.Asin,
                Title = response.Title,
                Authors = response.Authors?
                    .Select(a => a.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList(),
                Narrators = response.Narrators?
                    .Select(n => n.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList(),
                Genres = response.Genres?
                    .Select(g => g.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList(),
                Publisher = response.Publisher,
                Language = response.Language,
                Runtime = response.LengthMinutes,
                PublishedDate = response.ReleaseDate ?? response.PublishDate,
                // Audible returns book format as an enum label; "abridged" appears in content-type
                // for truncated editions. Both fields are optional so a missing source → false.
                Abridged = (response.BookFormat?.Contains("abridged", StringComparison.OrdinalIgnoreCase) == true)
                           || (response.ContentType?.Contains("abridged", StringComparison.OrdinalIgnoreCase) == true),
                AverageRating = response.AverageRating,
                NumRatings = response.NumRatings
            };
        }

        private async Task<AddOutcome> TryAddAsync(
            ImportList list,
            ImportListItem item,
            ResolvedImportListItem resolved,
            CancellationToken ct)
        {
            var metadata = new AudibleBookMetadata
            {
                Asin = resolved.Asin,
                Title = item.Title,
                Authors = item.Authors.Count > 0
                    ? new List<string>(item.Authors)
                    : (string.IsNullOrWhiteSpace(item.Author) ? new List<string>() : new List<string> { item.Author }),
                ImageUrl = item.ImageUrl,
                Isbn = string.IsNullOrWhiteSpace(item.Isbn) ? new List<string>() : new List<string> { item.Isbn },
                Source = "Audible"
            };

            // If we have a rich search-result snapshot, prefer its richer fields for metadata.
            if (resolved.SearchResult != null)
            {
                var primarySeries = resolved.SearchResult.Series?.FirstOrDefault();
                metadata.Title = resolved.SearchResult.Title ?? metadata.Title;
                metadata.Subtitle = resolved.SearchResult.Subtitle;
                metadata.ImageUrl = resolved.SearchResult.ImageUrl ?? metadata.ImageUrl;
                metadata.Runtime = resolved.SearchResult.LengthMinutes
                                   ?? resolved.SearchResult.RuntimeLengthMin
                                   ?? resolved.SearchResult.RuntimeMinutes;
                metadata.Language = resolved.SearchResult.Language;
                metadata.Publisher = resolved.SearchResult.Publisher;
                metadata.Narrators = resolved.SearchResult.Narrators?
                    .Select(n => n.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList();
                metadata.Genres = resolved.SearchResult.Genres?
                    .Select(g => g.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Cast<string>()
                    .ToList();
                metadata.Series = primarySeries?.Name;
                metadata.SeriesNumber = primarySeries?.Position;
                metadata.PublishedDate = resolved.SearchResult.ReleaseDate;
                if (!string.IsNullOrWhiteSpace(resolved.SearchResult.Isbn) && metadata.Isbn.Count == 0)
                {
                    metadata.Isbn = new List<string> { resolved.SearchResult.Isbn };
                }

                if (resolved.SearchResult.Authors is { Count: > 0 } audibleAuthors)
                {
                    metadata.Authors = audibleAuthors
                        .Select(a => a.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Cast<string>()
                        .ToList();
                }
            }

            var addRequest = new LibraryAddOperationRequest
            {
                Metadata = metadata,
                Monitored = list.ShouldMonitor,
                QualityProfileId = list.QualityProfileId,
                DestinationPath = list.RootFolderPath,
                AutoSearch = false,
                HistorySource = "ImportList",
                HistoryMessage = $"Audiobook '{metadata.Title}' added automatically from import list '{list.Name}'",
                SearchResult = null
            };

            try
            {
                var outcome = await _libraryAddService
                    .AddToLibraryAsync(addRequest, ct)
                    .ConfigureAwait(false);
                if (outcome.Added)
                {
                    return AddOutcome.Added;
                }

                if (outcome.AlreadyExists)
                {
                    return AddOutcome.AlreadyExists;
                }

                _logger.LogInformation(
                    "Import list {Id}: library-add returned neither Added nor AlreadyExists for '{Title}': {Message}",
                    list.Id, metadata.Title, outcome.Message);
                return AddOutcome.Failed;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogWarning(ex, "Import list {Id}: add failed for '{Title}'", list.Id, metadata.Title);
                return AddOutcome.Failed;
            }
        }

        /// <summary>
        /// Flush current counters to the open sync-log row. Non-fatal: a failed checkpoint logs
        /// a warning and the sync continues — the final <see cref="FinaliseSyncAsync"/> still
        /// records the definitive state.
        /// </summary>
        private async Task CheckpointCountersAsync(
            ImportListSyncLog log,
            ImportListSyncResult result,
            CancellationToken ct)
        {
            log.Fetched = result.Fetched;
            log.Added = result.Added;
            log.Exists = result.Exists;
            log.Filtered = result.Filtered;
            log.Missed = result.Missed;
            log.Failed = result.Failed;

            try
            {
                await _syncLogs.UpdateAsync(log, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogWarning(ex, "Sync-log checkpoint failed for log {LogId}; continuing run", log.Id);
            }
        }

        private async Task FinaliseSyncAsync(
            ImportList list,
            ImportListSyncLog log,
            ImportListSyncResult result,
            bool succeeded,
            string? error,
            CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            result.Succeeded = succeeded;
            result.ErrorMessage = error;

            log.CompletedAt = now;
            log.Fetched = result.Fetched;
            log.Added = result.Added;
            log.Exists = result.Exists;
            log.Filtered = result.Filtered;
            log.Missed = result.Missed;
            log.Failed = result.Failed;
            log.Succeeded = succeeded;
            log.ErrorMessage = TruncateError(error);

            try
            {
                await _syncLogs.UpdateAsync(log, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to persist sync log {LogId} for list {ListId}", log.Id, list.Id);
            }

            list.LastSyncedAt = now;
            list.LastError = succeeded ? null : TruncateError(error);
            if (succeeded)
            {
                list.LastSuccessfulSyncAt = now;
            }

            list.UpdatedAt = now;
            try
            {
                await _lists.UpsertAsync(list, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to persist list state for {ListId}", list.Id);
            }
        }

        private static string? TruncateError(string? message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return null;
            }

            return message.Length > 2048 ? message[..2048] : message;
        }

        /// <summary>
        /// Strip non-alphanumerics and uppercase — the internal form our repository/cache
        /// comparisons need. Returns <see cref="string.Empty"/> (never null) so set lookups are
        /// trivially correct when the input is missing.
        /// </summary>
        private static string NormalizeAsinForComparison(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var buffer = new char[value.Length];
            var len = 0;
            foreach (var c in value)
            {
                if (char.IsLetterOrDigit(c))
                {
                    buffer[len++] = char.ToUpperInvariant(c);
                }
            }

            return len == 0 ? string.Empty : new string(buffer, 0, len);
        }

        /// <summary>
        /// Loose title overlap check — splits both strings on whitespace and asserts at least
        /// 50% of the shorter side's non-trivial tokens appear in the other side. Picks off
        /// cases where Audible's first match is actually a different book with a similar genre.
        /// </summary>
        private static bool TitlesLooselyMatch(string? left, string? right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            static HashSet<string> Tokenize(string source)
            {
                return source
                    .Split(new[] { ' ', '\t', '-', '_', ':', ';', ',', '.', '!', '?', '(', ')', '[', ']', '\'', '"' },
                        StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.ToLowerInvariant())
                    .Where(t => t.Length >= 3)
                    .ToHashSet();
            }

            var l = Tokenize(left);
            var r = Tokenize(right);
            if (l.Count == 0 || r.Count == 0)
            {
                // If neither side yielded substantive tokens, fall back to a direct prefix check.
                return string.Equals(
                    left.Trim(),
                    right.Trim(),
                    StringComparison.OrdinalIgnoreCase);
            }

            var smaller = l.Count <= r.Count ? l : r;
            var bigger = ReferenceEquals(smaller, l) ? r : l;
            var overlap = smaller.Count(token => bigger.Contains(token));
            return overlap * 2 >= smaller.Count;
        }

        private enum AddOutcome
        {
            Added,
            AlreadyExists,
            Failed
        }
    }
}
