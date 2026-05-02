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
    /// <inheritdoc cref="IImportListSyncLogRepository"/>
    public class EfImportListSyncLogRepository : IImportListSyncLogRepository
    {
        private readonly ListenArrDbContext _db;

        public EfImportListSyncLogRepository(ListenArrDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<ImportListSyncLog> AddAsync(ImportListSyncLog log, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(log);

            _db.ImportListSyncLogs.Add(log);
            await _db.SaveChangesAsync(ct);
            return log;
        }

        public async Task<ImportListSyncLog> UpdateAsync(ImportListSyncLog log, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(log);

            // Attach as modified — the caller passes a detached/tracked entity from either path.
            var existing = await _db.ImportListSyncLogs.FindAsync(new object[] { log.Id }, ct);
            if (existing == null)
            {
                _db.ImportListSyncLogs.Add(log);
            }
            else
            {
                _db.Entry(existing).CurrentValues.SetValues(log);
            }

            await _db.SaveChangesAsync(ct);
            return existing ?? log;
        }

        public async Task<List<ImportListSyncLog>> GetRecentForListAsync(int importListId, int take = 25, CancellationToken ct = default)
        {
            if (take <= 0)
            {
                return new List<ImportListSyncLog>();
            }

            return await _db.ImportListSyncLogs
                .AsNoTracking()
                .Where(log => log.ImportListId == importListId)
                .OrderByDescending(log => log.StartedAt)
                .Take(take)
                .ToListAsync(ct);
        }

        public async Task<ImportListSyncLog?> GetByIdAsync(int id, CancellationToken ct = default)
        {
            return await _db.ImportListSyncLogs.FindAsync(new object[] { id }, ct);
        }

        public async Task<ImportListSyncLog?> TryBeginSyncAsync(int importListId, CancellationToken ct = default)
        {
            // The hard guarantee is the partial unique index:
            //   CREATE UNIQUE INDEX IX_ImportListSyncLogs_ActiveByList
            //     ON ImportListSyncLogs (ImportListId) WHERE CompletedAt IS NULL;
            // Two concurrent callers may both see no open row and both attempt INSERT — at most
            // one commits; the other fails with a UNIQUE constraint violation, which we catch
            // and report as "already running". We deliberately do NOT wrap in an explicit
            // transaction: SQLite writers serialize by default (single-writer), and the
            // in-memory EF provider used by some unit tests does not support transactions.
            // The SELECT + INSERT remain correct in both environments.
            var existing = await _db.ImportListSyncLogs
                .AsNoTracking()
                .Where(l => l.ImportListId == importListId && l.CompletedAt == null)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false);

            if (existing != null)
            {
                return null;
            }

            var log = new ImportListSyncLog
            {
                ImportListId = importListId,
                StartedAt = DateTime.UtcNow
            };
            _db.ImportListSyncLogs.Add(log);

            try
            {
                await _db.SaveChangesAsync(ct).ConfigureAwait(false);
                return log;
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                // Another caller beat us between the SELECT and INSERT. The partial unique index
                // did its job; report contention to the caller.
                _db.Entry(log).State = EntityState.Detached;
                return null;
            }
        }

        public async Task<ImportListSyncLog?> GetOpenForListAsync(int importListId, CancellationToken ct = default)
        {
            return await _db.ImportListSyncLogs
                .AsNoTracking()
                .Where(l => l.ImportListId == importListId && l.CompletedAt == null)
                .OrderBy(l => l.StartedAt)
                .FirstOrDefaultAsync(ct);
        }

        public async Task<int> ReapStaleSyncsAsync(TimeSpan staleAfter, string reapReason, CancellationToken ct = default)
        {
            if (staleAfter <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(staleAfter), "staleAfter must be positive.");
            }

            if (string.IsNullOrWhiteSpace(reapReason))
            {
                throw new ArgumentException("reapReason is required.", nameof(reapReason));
            }

            var cutoff = DateTime.UtcNow - staleAfter;
            var now = DateTime.UtcNow;
            var truncatedReason = reapReason.Length > 2048 ? reapReason[..2048] : reapReason;

            return await _db.ImportListSyncLogs
                .Where(l => l.CompletedAt == null && l.StartedAt < cutoff)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(l => l.CompletedAt, now)
                        .SetProperty(l => l.Succeeded, false)
                        .SetProperty(l => l.ErrorMessage, truncatedReason),
                    ct);
        }

        private static bool IsUniqueConstraintViolation(DbUpdateException ex)
        {
            // SQLite surfaces UNIQUE constraint violations as SQLITE_CONSTRAINT (19) or more
            // specifically SQLITE_CONSTRAINT_UNIQUE (2067). We match on the message text to
            // avoid a hard dependency on the Microsoft.Data.Sqlite types from the
            // infrastructure-facing interface.
            var message = ex.InnerException?.Message ?? ex.Message;
            return message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)
                   || message.Contains("IX_ImportListSyncLogs_ActiveByList", StringComparison.OrdinalIgnoreCase);
        }
    }
}
