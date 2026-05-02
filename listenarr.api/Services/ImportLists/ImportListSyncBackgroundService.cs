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

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Periodic sweep that invokes <see cref="IImportListSyncService.SyncDueListsAsync"/>. A
    /// singleton by framework contract, so collaborators (repositories, sync service) are resolved
    /// through a fresh <see cref="IServiceScope"/> each tick.
    /// </summary>
    /// <remarks>
    /// Cadence: the outer sweep runs every 10 minutes. Whether a given list actually syncs on a
    /// given sweep is decided by the per-list <c>SyncIntervalHours</c> — the sweep only *offers*
    /// the chance to sync; <c>GetDueForSyncAsync</c> filters to lists whose interval has elapsed.
    /// This matches Readarr's 5-minute scheduler tick with per-provider <c>MinRefreshInterval</c>
    /// gating.
    /// </remarks>
    public sealed class ImportListSyncBackgroundService : BackgroundService
    {
        /// <summary>Outer sweep interval. Leave unconfigurable for now — tune per-list instead.</summary>
        private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(10);

        /// <summary>Grace period before the first sweep so app startup isn't hammered.</summary>
        private static readonly TimeSpan StartupGrace = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Minimum age for an open sync-log row to be considered orphaned (owning process died
        /// without completing). Runs clock-conservatively: most syncs finish in seconds to
        /// minutes, so a six-hour floor catches genuine crashes without racing a slow run.
        /// </summary>
        private static readonly TimeSpan StaleSyncThreshold = TimeSpan.FromHours(6);

        private const string StaleSyncReapReason =
            "Sync log reaped: owning run did not complete within the stale-sync threshold.";

        private readonly ILogger<ImportListSyncBackgroundService> _logger;
        private readonly IServiceScopeFactory _scopeFactory;

        public ImportListSyncBackgroundService(
            ILogger<ImportListSyncBackgroundService> logger,
            IServiceScopeFactory scopeFactory)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "ImportListSyncBackgroundService started. Sweep every {Minutes} minute(s); per-list cadence from ImportList.SyncIntervalHours",
                SweepInterval.TotalMinutes);

            try
            {
                await Task.Delay(StartupGrace, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();

                    // Reap orphaned sync-log rows (owning process died mid-sync) BEFORE the
                    // sweep, so the partial unique index releases its hold and newly-due lists
                    // can acquire the single-flight lease.
                    var syncLogs = scope.ServiceProvider.GetRequiredService<IImportListSyncLogRepository>();
                    var reaped = await syncLogs
                        .ReapStaleSyncsAsync(StaleSyncThreshold, StaleSyncReapReason, stoppingToken)
                        .ConfigureAwait(false);
                    if (reaped > 0)
                    {
                        _logger.LogWarning(
                            "Reaped {Count} stale sync-log row(s) older than {Threshold}",
                            reaped, StaleSyncThreshold);
                    }

                    var sync = scope.ServiceProvider.GetRequiredService<IImportListSyncService>();
                    var count = await sync.SyncDueListsAsync(stoppingToken).ConfigureAwait(false);
                    if (count > 0)
                    {
                        _logger.LogInformation("ImportListSync completed: {Count} list(s) synced", count);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException ex)
                {
                    _logger.LogWarning(ex, "ImportListSync cycle canceled unexpectedly; continuing");
                }
                catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
                {
                    // Log-and-continue policy: a single failing sweep must NOT tear down the
                    // background service. The next sweep is another chance at success.
                    _logger.LogError(ex, "ImportListSync cycle failed");
                }

                try
                {
                    await Task.Delay(SweepInterval, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            _logger.LogInformation("ImportListSyncBackgroundService stopped");
        }
    }
}
