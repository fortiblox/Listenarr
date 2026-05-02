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
using Listenarr.Infrastructure.Models;
using Microsoft.EntityFrameworkCore;

namespace Listenarr.Infrastructure.Repositories
{
    /// <inheritdoc cref="IImportListRepository"/>
    public class EfImportListRepository : IImportListRepository
    {
        private readonly ListenArrDbContext _db;

        public EfImportListRepository(ListenArrDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<List<ImportList>> GetAllAsync(CancellationToken ct = default)
        {
            return await _db.ImportLists
                .AsNoTracking()
                .OrderBy(list => list.Name)
                .ToListAsync(ct);
        }

        public async Task<ImportList?> GetByIdAsync(int id, CancellationToken ct = default)
        {
            return await _db.ImportLists.FindAsync(new object[] { id }, ct);
        }

        public async Task<ImportList?> GetByNameAsync(string name, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return await _db.ImportLists
                .AsNoTracking()
                .FirstOrDefaultAsync(list => list.Name == name, ct);
        }

        public async Task<List<ImportList>> GetDueForSyncAsync(DateTime utcNow, CancellationToken ct = default)
        {
            // "Due" iff: enabled AND (never synced OR last-synced-at + intervalHours <= now).
            //
            // Translating "+ intervalHours" is awkward in SQLite via EF, so we materialize the
            // candidate rows (enabled + either never-synced OR past a generous max interval) and
            // apply the precise check in memory. The row count is small (tens of lists at most)
            // so this is acceptable — optimise if real deployments grow past a few hundred.
            var candidates = await _db.ImportLists
                .AsNoTracking()
                .Where(list => list.IsEnabled)
                .ToListAsync(ct);

            return candidates
                .Where(list => list.LastSuccessfulSyncAt == null
                               || list.LastSuccessfulSyncAt.Value.AddHours(Math.Max(list.SyncIntervalHours, 1)) <= utcNow)
                .OrderBy(list => list.LastSyncedAt ?? DateTime.MinValue)
                .ToList();
        }

        public async Task<ImportList> UpsertAsync(ImportList list, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(list);

            var existing = list.Id > 0
                ? await _db.ImportLists.FindAsync(new object[] { list.Id }, ct)
                : null;

            if (existing == null)
            {
                list.CreatedAt = list.UpdatedAt = DateTime.UtcNow;
                _db.ImportLists.Add(list);
                await _db.SaveChangesAsync(ct);
                return list;
            }

            list.CreatedAt = existing.CreatedAt;
            list.UpdatedAt = DateTime.UtcNow;
            _db.Entry(existing).CurrentValues.SetValues(list);
            await _db.SaveChangesAsync(ct);
            return existing;
        }

        public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
        {
            var entity = await _db.ImportLists.FindAsync(new object[] { id }, ct);
            if (entity == null)
            {
                return false;
            }

            _db.ImportLists.Remove(entity);
            await _db.SaveChangesAsync(ct);
            return true;
        }
    }
}
