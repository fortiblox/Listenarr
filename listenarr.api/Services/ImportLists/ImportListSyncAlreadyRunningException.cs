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
namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Thrown when <see cref="IImportListSyncService.SyncListAsync"/> is called for an import
    /// list that already has a sync in flight. The controller surfaces this as
    /// <c>409 Conflict</c>; the background sweeper catches and logs-and-skips.
    /// </summary>
    /// <remarks>
    /// The "in flight" check is performed via a single atomic
    /// <see cref="IImportListSyncLogRepository.TryBeginSyncAsync"/> call so that two concurrent
    /// callers (e.g. manual POST while the background sweeper is mid-run) can never both hold
    /// the lease.
    /// </remarks>
    public sealed class ImportListSyncAlreadyRunningException : InvalidOperationException
    {
        public int ImportListId { get; }

        public DateTime RunningSinceUtc { get; }

        public ImportListSyncAlreadyRunningException(int importListId, DateTime runningSinceUtc)
            : base($"Import list {importListId} is already syncing (since {runningSinceUtc:O}).")
        {
            ImportListId = importListId;
            RunningSinceUtc = runningSinceUtc;
        }
    }
}
