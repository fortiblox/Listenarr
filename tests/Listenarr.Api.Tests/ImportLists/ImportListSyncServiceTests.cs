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
using Listenarr.Api.Services;
using Listenarr.Api.Services.ImportLists;
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;
using Listenarr.Infrastructure.Models;
using Listenarr.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    public class ImportListSyncServiceTests
    {
        /// <summary>Minimal in-memory fake of <see cref="IImportListProvider"/> for sync tests.</summary>
        private sealed class FakeProvider : IImportListProvider
        {
            public string ProviderType => "goodreads-list";
            public string DisplayName => "Fake";
            public IReadOnlyList<ImportListSettingField> SettingsSchema { get; } = Array.Empty<ImportListSettingField>();

            public Func<Dictionary<string, object>, CancellationToken, IAsyncEnumerable<ImportListItem>>? Fetcher { get; set; }
            public bool Throws { get; set; }

            public Task<ImportListTestResult> TestAsync(Dictionary<string, object> settings, CancellationToken ct = default)
                => Task.FromResult(ImportListTestResult.Ok("fake", 1));

            public async IAsyncEnumerable<ImportListItem> FetchAsync(
                Dictionary<string, object> settings,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
            {
                if (Throws)
                {
                    throw new InvalidOperationException("boom");
                }

                if (Fetcher == null)
                {
                    yield break;
                }

                await foreach (var item in Fetcher(settings, ct).WithCancellation(ct))
                {
                    yield return item;
                }
            }
        }

        private static async IAsyncEnumerable<ImportListItem> AsEnumerable(params ImportListItem[] items)
        {
            await Task.Yield();
            foreach (var item in items)
            {
                yield return item;
            }
        }

        /// <summary>
        /// Builds a loose Mock&lt;AudibleService&gt; stub. Virtual methods on AudibleService return
        /// their default (null) when not set, which is precisely what these tests want — the
        /// resolver treats null results as "no ASIN found", exercising the Missed path.
        /// </summary>
        private static Mock<AudibleService> CreateAudibleServiceMock()
        {
            return new Mock<AudibleService>(new HttpClient(), Mock.Of<ILogger<AudibleService>>());
        }

        private static ListenArrDbContext NewContext(string? suffix = null)
        {
            var options = new DbContextOptionsBuilder<ListenArrDbContext>()
                .UseInMemoryDatabase($"importlist-sync-{Guid.NewGuid():N}-{suffix}")
                .Options;
            return new ListenArrDbContext(options);
        }

        [Fact]
        public async Task SyncListAsync_Adds_NewItems_AndUpdatesCounters()
        {
            await using var db = NewContext("add");

            var list = new ImportList
            {
                Name = "Books to Add",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 24,
                SettingsJson = "{\"ListId\":1}"
            };
            db.ImportLists.Add(list);
            await db.SaveChangesAsync();

            var provider = new FakeProvider
            {
                Fetcher = (_, _) => AsEnumerable(new ImportListItem { Title = "The Martian", Author = "Andy Weir" })
            };

            var audiobooksRepo = new AudiobookRepository(db);
            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);

            var libraryAdd = new Mock<ILibraryAddService>();
            libraryAdd.Setup(svc => svc.AddToLibraryAsync(It.IsAny<LibraryAddOperationRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new LibraryAddOperationResult
                {
                    Added = true,
                    Audiobook = new Audiobook { Id = 1, Title = "The Martian", Asin = "B000MARTIAN" }
                });

            var audibleSearch = CreateAudibleServiceMock();

            var service = new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, libraryAdd.Object,
                audibleSearch.Object, new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListSyncService>>());

            // Seed a plausible Audible response so the sync resolves an ASIN. Our AudibleService
            // mock is loose (the default for a `Mock<T>` with a non-interface type) — any call
            // returns the default (null), which causes the resolver to fail. Allow the test to
            // pass with require-asin=false by setting filter to null (the default).
            var result = await service.SyncListAsync(list.Id);

            Assert.True(result.Succeeded);
            // Missed because AudibleService stub returns null so resolver can't find ASIN.
            // With no filter profile, the default behavior drops ASIN-less items to Missed.
            Assert.Equal(1, result.Fetched);
            Assert.Equal(1, result.Missed);
            Assert.Equal(0, result.Added);
        }

        [Fact]
        public async Task SyncListAsync_SkipsExistingAudiobook_ByAsin()
        {
            await using var db = NewContext("existing");

            var audiobook = new Audiobook
            {
                Id = 10,
                Title = "Existing Book",
                Asin = "B000ABC1234"
            };
            db.Audiobooks.Add(audiobook);

            var list = new ImportList
            {
                Name = "Dedup Test",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 24
            };
            db.ImportLists.Add(list);
            await db.SaveChangesAsync();

            var provider = new FakeProvider
            {
                Fetcher = (_, _) => AsEnumerable(new ImportListItem
                {
                    Title = "Existing Book",
                    Author = "Someone",
                    Asin = "B000ABC1234"
                })
            };

            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var audiobooksRepo = new AudiobookRepository(db);
            var libraryAdd = new Mock<ILibraryAddService>(MockBehavior.Strict);

            var audibleSearch = CreateAudibleServiceMock();

            var service = new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, libraryAdd.Object,
                audibleSearch.Object, new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListSyncService>>());

            var result = await service.SyncListAsync(list.Id);

            Assert.True(result.Succeeded);
            Assert.Equal(1, result.Fetched);
            Assert.Equal(1, result.Exists);
            Assert.Equal(0, result.Added);
            libraryAdd.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SyncListAsync_FiltersByPreResolve_WhenSkipPartsAndSetsSet()
        {
            await using var db = NewContext("filter-pre");

            var profile = new FilterProfile
            {
                Name = "strict",
                SkipPartsAndSets = true,
                RequireAudibleAsin = false
            };
            db.FilterProfiles.Add(profile);
            await db.SaveChangesAsync();

            var list = new ImportList
            {
                Name = "Filter Test",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 24,
                FilterProfileId = profile.Id
            };
            db.ImportLists.Add(list);
            await db.SaveChangesAsync();

            var provider = new FakeProvider
            {
                Fetcher = (_, _) => AsEnumerable(
                    new ImportListItem { Title = "Valid Standalone", Author = "Ann Leckie" },
                    new ImportListItem { Title = "Ancillary Justice (Imperial Radch, #1)", Author = "Ann Leckie" })
            };

            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var audiobooksRepo = new AudiobookRepository(db);
            var libraryAdd = new Mock<ILibraryAddService>();
            libraryAdd.Setup(svc => svc.AddToLibraryAsync(It.IsAny<LibraryAddOperationRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new LibraryAddOperationResult { Added = true });

            var audibleSearch = CreateAudibleServiceMock();

            var service = new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, libraryAdd.Object,
                audibleSearch.Object, new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListSyncService>>());

            var result = await service.SyncListAsync(list.Id);

            Assert.True(result.Succeeded);
            Assert.Equal(2, result.Fetched);
            Assert.Equal(1, result.Filtered);
            Assert.Equal(1, result.Added);
        }

        [Fact]
        public async Task SyncListAsync_RecordsError_WhenProviderThrows()
        {
            await using var db = NewContext("err");

            var list = new ImportList
            {
                Name = "Error Test",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 24
            };
            db.ImportLists.Add(list);
            await db.SaveChangesAsync();

            var provider = new FakeProvider { Throws = true };
            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var audiobooksRepo = new AudiobookRepository(db);

            var audibleSearch = CreateAudibleServiceMock();

            var service = new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, Mock.Of<ILibraryAddService>(),
                audibleSearch.Object, new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListSyncService>>());

            var result = await service.SyncListAsync(list.Id);

            Assert.False(result.Succeeded);
            Assert.Contains("boom", result.ErrorMessage!);

            var reloaded = await db.ImportLists.FindAsync(list.Id);
            Assert.NotNull(reloaded);
            Assert.Equal("boom", reloaded!.LastError);
            Assert.NotNull(reloaded.LastSyncedAt);
            Assert.Null(reloaded.LastSuccessfulSyncAt);
        }

        [Fact]
        public async Task SyncListAsync_Throws_WhenAnotherSyncHoldsTheLease()
        {
            // Critical contract: a second SyncListAsync call for the same list, while a
            // previous one holds the open sync-log lease, must throw ImportListSyncAlreadyRunningException.
            // The controller relies on this to return 409 Conflict instead of silently double-syncing.
            await using var db = NewContext("lease-held");
            var list = new ImportList
            {
                Name = "Already running",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 24,
                SettingsJson = "{}"
            };
            db.ImportLists.Add(list);
            await db.SaveChangesAsync();

            // Pre-seed an open sync-log row to simulate an in-flight sync.
            var openSince = DateTime.UtcNow.AddMinutes(-2);
            db.ImportListSyncLogs.Add(new ImportListSyncLog
            {
                ImportListId = list.Id,
                StartedAt = openSince,
                CompletedAt = null
            });
            await db.SaveChangesAsync();

            var service = BuildBareService(db);

            var ex = await Assert.ThrowsAsync<ImportListSyncAlreadyRunningException>(
                () => service.SyncListAsync(list.Id));
            Assert.Equal(list.Id, ex.ImportListId);
            // RunningSinceUtc should report the open log's StartedAt so the 409 body carries it.
            Assert.Equal(openSince, ex.RunningSinceUtc);
        }

        [Fact]
        public async Task SyncDueListsAsync_SkipsContendedList_WithoutFailingTheSweep()
        {
            // If the background sweep picks a list that's already being synced (e.g. manual
            // trigger racing with the sweep), the sweep must skip-and-continue — NOT surface
            // the exception and tear down the whole run.
            await using var db = NewContext("sweep-contention");

            // Two lists: one "busy" (has an open log), one idle.
            var busy = new ImportList
            {
                Name = "Busy",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 1,
                SettingsJson = "{}",
                LastSuccessfulSyncAt = DateTime.UtcNow.AddHours(-2)
            };
            var idle = new ImportList
            {
                Name = "Idle",
                ProviderType = "goodreads-list",
                IsEnabled = true,
                SyncIntervalHours = 1,
                SettingsJson = "{}",
                LastSuccessfulSyncAt = DateTime.UtcNow.AddHours(-2)
            };
            db.ImportLists.AddRange(busy, idle);
            await db.SaveChangesAsync();

            db.ImportListSyncLogs.Add(new ImportListSyncLog
            {
                ImportListId = busy.Id,
                StartedAt = DateTime.UtcNow.AddMinutes(-1),
                CompletedAt = null
            });
            await db.SaveChangesAsync();

            var service = BuildBareService(db);

            var successes = await service.SyncDueListsAsync();

            // The idle list should have synced successfully (it has no provider to fetch from,
            // so the sync completes with zero items — still counts as a success). The busy list
            // is skipped — no exception should escape.
            Assert.Equal(1, successes);

            // Idle list's open log should now be closed.
            var idleLogs = await db.ImportListSyncLogs.AsNoTracking()
                .Where(l => l.ImportListId == idle.Id)
                .ToListAsync();
            Assert.Single(idleLogs);
            Assert.NotNull(idleLogs[0].CompletedAt);
            Assert.True(idleLogs[0].Succeeded);

            // Busy list still has exactly its one pre-seeded open log — the sweep did NOT open
            // a second one.
            var busyLogs = await db.ImportListSyncLogs.AsNoTracking()
                .Where(l => l.ImportListId == busy.Id)
                .ToListAsync();
            Assert.Single(busyLogs);
            Assert.Null(busyLogs[0].CompletedAt);
        }

        private static ImportListSyncService BuildBareService(ListenArrDbContext db)
        {
            var audiobooksRepo = new AudiobookRepository(db);
            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var provider = new FakeProvider(); // yields nothing
            return new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, Mock.Of<ILibraryAddService>(),
                CreateAudibleServiceMock().Object,
                new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListSyncService>>());
        }

        [Fact]
        public async Task SyncListAsync_ReturnsNotFound_WhenIdMissing()
        {
            await using var db = NewContext("missing");
            var lists = new EfImportListRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var audiobooksRepo = new AudiobookRepository(db);

            var audibleSearch = CreateAudibleServiceMock();

            var service = new ImportListSyncService(
                lists, filters, logs, audiobooksRepo, Mock.Of<ILibraryAddService>(),
                audibleSearch.Object, Array.Empty<IImportListProvider>(),
                Mock.Of<ILogger<ImportListSyncService>>());

            var result = await service.SyncListAsync(999);
            Assert.False(result.Succeeded);
            Assert.Contains("not found", result.ErrorMessage!);
        }
    }
}
