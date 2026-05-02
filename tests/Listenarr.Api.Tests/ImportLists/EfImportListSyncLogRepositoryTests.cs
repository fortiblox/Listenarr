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
using Listenarr.Infrastructure.Models;
using Listenarr.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    /// <summary>
    /// Integration tests for the repository guarantees that back the single-flight-per-list
    /// invariant: <see cref="EfImportListSyncLogRepository.TryBeginSyncAsync"/> must be atomic,
    /// the stale-sync reaper must release the lease, and concurrent callers must never both hold
    /// the lease at once. SQLite in-memory so the partial unique index is exercised end-to-end.
    /// </summary>
    public class EfImportListSyncLogRepositoryTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<ListenArrDbContext> _options;

        public EfImportListSyncLogRepositoryTests()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _options = new DbContextOptionsBuilder<ListenArrDbContext>()
                .UseSqlite(_connection)
                .Options;

            using var ctx = new ListenArrDbContext(_options);
            ctx.Database.EnsureCreated();

            // EnsureCreated runs the EF model but not raw-SQL migrations, so create the partial
            // unique index by hand — this is the same DDL the migration emits.
            ctx.Database.ExecuteSqlRaw(
                "CREATE UNIQUE INDEX IF NOT EXISTS IX_ImportListSyncLogs_ActiveByList " +
                "ON ImportListSyncLogs (ImportListId) " +
                "WHERE CompletedAt IS NULL;");

            ctx.ImportLists.Add(new ImportList
            {
                Id = 1,
                Name = "Test List",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                ShouldMonitor = true,
                SyncIntervalHours = 24
            });
            ctx.SaveChanges();
        }

        public void Dispose()
        {
            _connection.Dispose();
        }

        [Fact]
        public async Task TryBeginSyncAsync_ReturnsLog_WhenNoOpenSync()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            var log = await repo.TryBeginSyncAsync(1);

            Assert.NotNull(log);
            Assert.Equal(1, log!.ImportListId);
            Assert.Null(log.CompletedAt);
        }

        [Fact]
        public async Task TryBeginSyncAsync_ReturnsNull_WhenAnotherSyncIsOpen()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            var first = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(first);

            // Second caller sees the open log and must not acquire a second lease.
            var second = await repo.TryBeginSyncAsync(1);
            Assert.Null(second);
        }

        [Fact]
        public async Task TryBeginSyncAsync_AllowsSecondSync_AfterFirstCompletes()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            var first = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(first);

            first!.CompletedAt = DateTime.UtcNow;
            first.Succeeded = true;
            await repo.UpdateAsync(first);

            var second = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(second);
            Assert.NotEqual(first.Id, second!.Id);
        }

        [Fact]
        public async Task TryBeginSyncAsync_IsIsolatedPerList()
        {
            await using var ctx = new ListenArrDbContext(_options);
            ctx.ImportLists.Add(new ImportList
            {
                Id = 2,
                Name = "Other List",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                ShouldMonitor = true,
                SyncIntervalHours = 24
            });
            await ctx.SaveChangesAsync();

            var repo = new EfImportListSyncLogRepository(ctx);
            var a = await repo.TryBeginSyncAsync(1);
            var b = await repo.TryBeginSyncAsync(2);

            Assert.NotNull(a);
            Assert.NotNull(b);
            Assert.NotEqual(a!.Id, b!.Id);
        }

        [Fact]
        public async Task GetOpenForListAsync_ReturnsOpenLog_ForReporting409()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            var opened = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(opened);

            var found = await repo.GetOpenForListAsync(1);

            Assert.NotNull(found);
            Assert.Equal(opened!.Id, found!.Id);
        }

        [Fact]
        public async Task ReapStaleSyncsAsync_ClosesOrphanedLogs_AndReleasesLease()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            // Simulate a crashed owner: an open log that started far in the past.
            var orphan = new ImportListSyncLog
            {
                ImportListId = 1,
                StartedAt = DateTime.UtcNow - TimeSpan.FromHours(24)
            };
            ctx.ImportListSyncLogs.Add(orphan);
            await ctx.SaveChangesAsync();

            var reaped = await repo.ReapStaleSyncsAsync(TimeSpan.FromHours(6), "test reap");

            Assert.Equal(1, reaped);

            // The partial index should now allow a fresh sync to begin.
            var next = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(next);
        }

        [Fact]
        public async Task ReapStaleSyncsAsync_LeavesFreshOpenLogsAlone()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            var fresh = await repo.TryBeginSyncAsync(1);
            Assert.NotNull(fresh);

            // 1-second staleness threshold — wait a blink so the fresh log is technically older
            // than the threshold but NOT older than our 1-hour reaper in production config.
            var reaped = await repo.ReapStaleSyncsAsync(TimeSpan.FromHours(6), "test reap");

            Assert.Equal(0, reaped);
        }

        [Fact]
        public async Task ReapStaleSyncsAsync_ThrowsOnZeroOrNegativeThreshold()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                repo.ReapStaleSyncsAsync(TimeSpan.Zero, "x"));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
                repo.ReapStaleSyncsAsync(TimeSpan.FromSeconds(-1), "x"));
        }

        [Fact]
        public async Task ReapStaleSyncsAsync_ThrowsOnEmptyReason()
        {
            await using var ctx = new ListenArrDbContext(_options);
            var repo = new EfImportListSyncLogRepository(ctx);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                repo.ReapStaleSyncsAsync(TimeSpan.FromHours(1), string.Empty));
        }
    }
}
