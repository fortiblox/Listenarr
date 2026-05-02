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
    /// <summary>
    /// Persistence contract for import-list CRUD and scheduling queries.
    /// </summary>
    public interface IImportListRepository
    {
        /// <summary>Returns every import list, ordered by <see cref="ImportList.Name"/>.</summary>
        Task<List<ImportList>> GetAllAsync(CancellationToken ct = default);

        /// <summary>Returns the list with the given id, or null if none matches.</summary>
        Task<ImportList?> GetByIdAsync(int id, CancellationToken ct = default);

        /// <summary>Returns the list with the given (case-sensitive) name, or null if none matches.</summary>
        Task<ImportList?> GetByNameAsync(string name, CancellationToken ct = default);

        /// <summary>
        /// Returns every enabled list whose <see cref="ImportList.LastSyncedAt"/> is null or
        /// older than the supplied cutoff. Used by the scheduled sync background service.
        /// </summary>
        Task<List<ImportList>> GetDueForSyncAsync(DateTime utcNow, CancellationToken ct = default);

        /// <summary>Insert or update — matches the existing Listenarr repository pattern.</summary>
        Task<ImportList> UpsertAsync(ImportList list, CancellationToken ct = default);

        /// <summary>Deletes the list and its sync logs (cascade). Returns true if a row was removed.</summary>
        Task<bool> DeleteAsync(int id, CancellationToken ct = default);
    }
}
