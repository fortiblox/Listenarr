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

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Orchestrates a single import-list sync: fetch → filter → resolve → dedupe → add.
    /// </summary>
    public interface IImportListSyncService
    {
        /// <summary>
        /// Sync a single list identified by database id. Writes a sync-log row at start, updates
        /// it at completion, and returns the aggregate counters. Idempotent: running it twice in
        /// a row on the same list is safe (the second run will see every item as already-exists).
        /// </summary>
        Task<ImportListSyncResult> SyncListAsync(int importListId, CancellationToken ct = default);

        /// <summary>
        /// Sync every list whose <see cref="ImportList.LastSuccessfulSyncAt"/> is older than its
        /// <see cref="ImportList.SyncIntervalHours"/>. Returns the count of lists that completed
        /// successfully. Invoked by the scheduled background service.
        /// </summary>
        Task<int> SyncDueListsAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Aggregate result of a single <see cref="IImportListSyncService.SyncListAsync"/> call.
    /// Mirrors the columns on <see cref="ImportListSyncLog"/>.
    /// </summary>
    public sealed class ImportListSyncResult
    {
        /// <summary>ID of the <see cref="ImportListSyncLog"/> row written for this run.</summary>
        public int SyncLogId { get; set; }

        /// <summary>Items returned by the provider (pre-filter).</summary>
        public int Fetched { get; set; }

        /// <summary>Items added to the library.</summary>
        public int Added { get; set; }

        /// <summary>Items skipped because a matching audiobook already exists.</summary>
        public int Exists { get; set; }

        /// <summary>Items dropped by the filter profile.</summary>
        public int Filtered { get; set; }

        /// <summary>Items that couldn't be resolved to an Audible ASIN.</summary>
        public int Missed { get; set; }

        /// <summary>Items that errored during the add step.</summary>
        public int Failed { get; set; }

        /// <summary>True iff no fatal error interrupted the sync.</summary>
        public bool Succeeded { get; set; }

        /// <summary>Error message if <see cref="Succeeded"/> is false.</summary>
        public string? ErrorMessage { get; set; }
    }
}
