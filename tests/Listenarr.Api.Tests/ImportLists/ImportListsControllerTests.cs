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
using Listenarr.Api.Controllers;
using Listenarr.Api.Models.ImportLists;
using Listenarr.Api.Services.ImportLists;
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;
using Listenarr.Infrastructure.Models;
using Listenarr.Infrastructure.Repositories;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    public class ImportListsControllerTests
    {
        private sealed class StubProvider : IImportListProvider
        {
            public string ProviderType => "goodreads-list";
            public string DisplayName => "Goodreads List";
            public IReadOnlyList<ImportListSettingField> SettingsSchema { get; } = new[]
            {
                new ImportListSettingField { Name = "ListId", Label = "List ID", Type = "int", Required = true },
                // Non-required secret field — exercises the mask-on-read + preserve-on-blank
                // contract that Update_PreservesSettingKeys_WhenSubmittedAsBlank validates.
                new ImportListSettingField { Name = "ApiKey", Label = "API Key", Type = "string", Required = false, IsSecret = true }
            };
            public Func<ImportListTestResult> TestResponder { get; set; } = () => ImportListTestResult.Ok("fake", 1);

            public Task<ImportListTestResult> TestAsync(Dictionary<string, object> settings, CancellationToken ct = default)
                => Task.FromResult(TestResponder());
            public async IAsyncEnumerable<ImportListItem> FetchAsync(Dictionary<string, object> settings,
                [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
            {
                await Task.Yield();
                yield break;
            }
        }

        private static (ImportListsController controller, ListenArrDbContext db, Mock<IImportListSyncService> sync, StubProvider provider)
            CreateController(string? name = null)
        {
            var options = new DbContextOptionsBuilder<ListenArrDbContext>()
                .UseInMemoryDatabase($"importlist-ctrl-{Guid.NewGuid():N}-{name}")
                .Options;
            var db = new ListenArrDbContext(options);
            var lists = new EfImportListRepository(db);
            var filters = new EfFilterProfileRepository(db);
            var logs = new EfImportListSyncLogRepository(db);
            var qualityRepo = new QualityProfileRepository(db);
            var rootFolders = new Mock<IRootFolderRepository>();
            rootFolders
                .Setup(r => r.GetByPathAsync(It.IsAny<string>()))
                .ReturnsAsync((string path) => new RootFolder { Id = 1, Path = path });
            var sync = new Mock<IImportListSyncService>();
            var provider = new StubProvider();

            var controller = new ImportListsController(
                lists, filters, logs, sync.Object, qualityRepo,
                rootFolders.Object,
                new[] { (IImportListProvider)provider },
                Mock.Of<ILogger<ImportListsController>>());

            return (controller, db, sync, provider);
        }

        [Fact]
        public async Task GetAll_ReturnsAllLists()
        {
            var (controller, db, _, _) = CreateController("getall");
            db.ImportLists.Add(new ImportList { Name = "A", ProviderType = "goodreads-list" });
            db.ImportLists.Add(new ImportList { Name = "B", ProviderType = "goodreads-list" });
            await db.SaveChangesAsync();

            var result = await controller.GetAll(CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var payload = Assert.IsAssignableFrom<IEnumerable<ImportListResponse>>(ok.Value);
            Assert.Equal(2, payload.Count());
        }

        [Fact]
        public async Task Create_PersistsList()
        {
            var (controller, db, _, _) = CreateController("create");
            var request = new CreateImportListRequest
            {
                Name = "My Best Books",
                ProviderType = "goodreads-list",
                Settings = new Dictionary<string, object> { ["ListId"] = 1 }
            };

            var result = await controller.Create(request, CancellationToken.None);
            var created = Assert.IsType<CreatedAtActionResult>(result.Result);
            var response = Assert.IsType<ImportListResponse>(created.Value);
            Assert.Equal("My Best Books", response.Name);
            Assert.NotEqual(0, response.Id);

            Assert.Single(db.ImportLists);
        }

        [Fact]
        public async Task Create_RejectsUnknownProvider()
        {
            var (controller, _, _, _) = CreateController("create-bad");
            var result = await controller.Create(new CreateImportListRequest
            {
                Name = "bad",
                ProviderType = "nope"
            }, CancellationToken.None);
            AssertValidationProblem(result.Result);
        }

        [Fact]
        public async Task Create_RejectsDuplicateName()
        {
            var (controller, db, _, _) = CreateController("create-dup");
            db.ImportLists.Add(new ImportList { Name = "Dup", ProviderType = "goodreads-list" });
            await db.SaveChangesAsync();

            var result = await controller.Create(new CreateImportListRequest
            {
                Name = "Dup",
                ProviderType = "goodreads-list",
                Settings = new Dictionary<string, object> { ["ListId"] = 1 }
            }, CancellationToken.None);
            AssertValidationProblem(result.Result);
        }

        /// <summary>
        /// The controller surfaces validation failures through <c>ControllerBase.ValidationProblem</c>,
        /// which returns a 400 <see cref="ObjectResult"/> carrying a
        /// <see cref="ValidationProblemDetails"/> body (NOT the legacy
        /// <see cref="BadRequestObjectResult"/> wrapper). Assert on status code + body type so
        /// the tests pin the contract consumers actually see.
        /// </summary>
        private static void AssertValidationProblem(IActionResult? result)
        {
            var objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
            Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
            Assert.IsType<ValidationProblemDetails>(objectResult.Value);
        }

        [Fact]
        public async Task Update_PreservesSecretSettings_WhenSubmittedAsBlank_AndMasksOnResponse()
        {
            // Contract: on PUT with a blank value for a secret-typed field, the stored value is
            // kept (merge-preserve). On response, every secret field is masked to the empty
            // sentinel so credentials never leave the server. The two halves are separately
            // observable — the in-memory DbContext row shows the true stored value, and the
            // HTTP response shows the mask.
            var (controller, db, _, _) = CreateController("update");
            var stored = new ImportList
            {
                Name = "Existing",
                ProviderType = "goodreads-list",
                Settings = new Dictionary<string, object>
                {
                    ["ListId"] = 99,
                    ["ApiKey"] = "secret"
                }
            };
            db.ImportLists.Add(stored);
            await db.SaveChangesAsync();

            var update = new UpdateImportListRequest
            {
                Name = "Existing",
                ProviderType = "goodreads-list",
                Settings = new Dictionary<string, object>
                {
                    ["ListId"] = 99,
                    ["ApiKey"] = string.Empty
                }
            };
            var result = await controller.Update(stored.Id, update, CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<ImportListResponse>(ok.Value);

            // Response: ApiKey is masked to the sentinel (empty string).
            Assert.True(response.Settings.ContainsKey("ApiKey"));
            Assert.Equal(ImportListsController.MaskedSecretSentinel, response.Settings["ApiKey"]);

            // Persistence: the original secret is intact under the hood.
            var persisted = await db.ImportLists.AsNoTracking().SingleAsync(l => l.Id == stored.Id);
            Assert.Equal("secret", persisted.Settings["ApiKey"].ToString());
        }

        [Fact]
        public async Task Update_RejectsProviderTypeChange()
        {
            // ProviderType is immutable after create. The settings bag is provider-specific;
            // rebinding under a different provider would silently corrupt or drop fields.
            var (controller, db, _, _) = CreateController("update-provider");
            var stored = new ImportList
            {
                Name = "Existing",
                ProviderType = "goodreads-list",
                Settings = new Dictionary<string, object> { ["ListId"] = 1 }
            };
            db.ImportLists.Add(stored);
            await db.SaveChangesAsync();

            var update = new UpdateImportListRequest
            {
                Name = "Existing",
                ProviderType = "mdblist", // different provider — must be rejected
                Settings = new Dictionary<string, object> { ["ListId"] = 1 }
            };

            var result = await controller.Update(stored.Id, update, CancellationToken.None);

            AssertValidationProblem(result.Result);

            // Stored row was not mutated.
            var unchanged = await db.ImportLists.AsNoTracking().SingleAsync(l => l.Id == stored.Id);
            Assert.Equal("goodreads-list", unchanged.ProviderType);
        }

        [Fact]
        public async Task Delete_RemovesRecord()
        {
            var (controller, db, _, _) = CreateController("delete");
            db.ImportLists.Add(new ImportList { Name = "Delete Me", ProviderType = "goodreads-list" });
            await db.SaveChangesAsync();
            var id = db.ImportLists.Single().Id;

            var result = await controller.Delete(id, CancellationToken.None);
            Assert.IsType<NoContentResult>(result);
            Assert.Empty(db.ImportLists);
        }

        [Fact]
        public async Task TestDraft_InvokesProvider()
        {
            var (controller, _, _, provider) = CreateController("test-draft");
            provider.TestResponder = () => ImportListTestResult.Ok("draft ok", 7);

            var result = await controller.TestDraft(new CreateImportListRequest
            {
                Name = "Probe",
                ProviderType = "goodreads-list"
            }, CancellationToken.None);

            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var response = Assert.IsType<ImportListTestResponse>(ok.Value);
            Assert.True(response.Success);
            Assert.Equal(7, response.SampleItemCount);
        }

        [Fact]
        public async Task Test_InvokesSyncService_ForStoredList()
        {
            var (controller, db, sync, _) = CreateController("test-stored");
            db.ImportLists.Add(new ImportList
            {
                Name = "stored",
                ProviderType = "goodreads-list"
            });
            await db.SaveChangesAsync();
            var id = db.ImportLists.Single().Id;

            var result = await controller.Test(id, CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(result.Result);
            Assert.IsType<ImportListTestResponse>(ok.Value);
            sync.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Sync_Triggers_SyncService()
        {
            var (controller, db, sync, _) = CreateController("sync");
            db.ImportLists.Add(new ImportList { Name = "sync", ProviderType = "goodreads-list" });
            await db.SaveChangesAsync();
            var id = db.ImportLists.Single().Id;

            sync.Setup(s => s.SyncListAsync(id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ImportListSyncResult { Succeeded = true, Added = 1 });

            var result = await controller.Sync(id, CancellationToken.None);
            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var payload = Assert.IsType<ImportListSyncResult>(ok.Value);
            Assert.True(payload.Succeeded);
            sync.Verify(s => s.SyncListAsync(id, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public void GetSchema_ReturnsRegisteredProviders()
        {
            var (controller, _, _, _) = CreateController("schema");
            var result = controller.GetSchema();
            var ok = Assert.IsType<OkObjectResult>(result.Result);
            var schema = Assert.IsType<List<ImportListSchemaResponse>>(ok.Value);
            Assert.Single(schema);
            Assert.Equal("goodreads-list", schema[0].ProviderType);
            Assert.Contains(schema[0].SettingsFields, f => f.Name == "ListId");
        }
    }
}
