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
using Listenarr.Domain.Models;

namespace Listenarr.Application.Repositories
{
    /// <summary>Persistence contract for sync-log audit rows.</summary>
    public interface IImportListSyncLogRepository
    {
        /// <summary>Insert a new log row. The caller MUST assign <see cref="ImportListSyncLog.ImportListId"/>.</summary>
        Task<ImportListSyncLog> AddAsync(ImportListSyncLog log, CancellationToken ct = default);

        /// <summary>Update an existing log (typically to set completion fields).</summary>
        Task<ImportListSyncLog> UpdateAsync(ImportListSyncLog log, CancellationToken ct = default);

        /// <summary>
        /// Returns the most recent <paramref name="take"/> logs for the given list, newest first.
        /// </summary>
        Task<List<ImportListSyncLog>> GetRecentForListAsync(int importListId, int take = 25, CancellationToken ct = default);

        /// <summary>Returns a single log by id, or null if none matches.</summary>
        Task<ImportListSyncLog?> GetByIdAsync(int id, CancellationToken ct = default);

        /// <summary>
        /// Atomically open a new sync log for <paramref name="importListId"/>, enforcing the
        /// single-flight-per-list invariant. Returns the inserted log on success, or <c>null</c>
        /// when another sync is already in flight for the same list (a partial unique index on
        /// <c>CompletedAt IS NULL</c> guarantees at most one open row per list). Callers that get
        /// <c>null</c> should expose the contention — controllers return <c>409 Conflict</c>,
        /// the background sweeper logs-and-skips.
        /// </summary>
        Task<ImportListSyncLog?> TryBeginSyncAsync(int importListId, CancellationToken ct = default);

        /// <summary>
        /// Look up the oldest open sync log for a list (the one holding the single-flight lease).
        /// Used by the controller to report "already running since T" in the 409 response body.
        /// </summary>
        Task<ImportListSyncLog?> GetOpenForListAsync(int importListId, CancellationToken ct = default);

        /// <summary>
        /// Reaper for sync logs whose owning process crashed before completing. Any open row
        /// (<c>CompletedAt IS NULL</c>) with <c>StartedAt &lt; UtcNow - staleAfter</c> is marked
        /// failed with <paramref name="reapReason"/> so the partial unique index clears and new
        /// syncs can proceed. Returns the number of rows reaped.
        /// </summary>
        Task<int> ReapStaleSyncsAsync(TimeSpan staleAfter, string reapReason, CancellationToken ct = default);
    }
}
