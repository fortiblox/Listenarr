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
using Listenarr.Api.Services.ImportLists;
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
    /// <summary>
    /// Pins the invariant that seeded filter profiles (those carrying a non-null
    /// <see cref="FilterProfile.SeedSlug"/>) cannot be deleted via the HTTP surface. The seeder
    /// would recreate them on next startup under a new id and orphan any referencing
    /// <see cref="ImportList.FilterProfileId"/>, so we gate delete at the controller and tell
    /// the operator to rename or empty the rules instead.
    /// </summary>
    public class FilterProfilesControllerSeededDeleteTests
    {
        private static FilterProfilesController CreateController(out ListenArrDbContext db, string? suffix = null)
        {
            var options = new DbContextOptionsBuilder<ListenArrDbContext>()
                .UseInMemoryDatabase($"filterprof-seeded-delete-{Guid.NewGuid():N}-{suffix}")
                .Options;
            db = new ListenArrDbContext(options);
            var repo = new EfFilterProfileRepository(db);
            return new FilterProfilesController(repo, Mock.Of<ILogger<FilterProfilesController>>());
        }

        [Fact]
        public async Task Delete_ReturnsConflict_WhenProfileIsSystemSeeded()
        {
            var controller = CreateController(out var db, "seeded");
            var seeded = new FilterProfile
            {
                Name = "readarr-parity",
                SeedSlug = FilterProfileSeeder.ReadarrParitySlug,
                SkipPartsAndSets = true,
                RequireAudibleAsin = true
            };
            db.FilterProfiles.Add(seeded);
            await db.SaveChangesAsync();

            var result = await controller.Delete(seeded.Id, CancellationToken.None);

            var conflict = Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(StatusCodes.Status409Conflict, conflict.StatusCode);

            // Profile is still persisted.
            Assert.True(await db.FilterProfiles.AsNoTracking().AnyAsync(p => p.Id == seeded.Id));
        }

        [Fact]
        public async Task Delete_ReturnsNoContent_WhenProfileIsUserOwned()
        {
            // The seed protection only fires when SeedSlug is set — a user-created profile must
            // still be freely deletable.
            var controller = CreateController(out var db, "user");
            var user = new FilterProfile
            {
                Name = "my-custom",
                SeedSlug = null,
                SkipPartsAndSets = false
            };
            db.FilterProfiles.Add(user);
            await db.SaveChangesAsync();

            var result = await controller.Delete(user.Id, CancellationToken.None);

            Assert.IsType<NoContentResult>(result);
            Assert.False(await db.FilterProfiles.AsNoTracking().AnyAsync(p => p.Id == user.Id));
        }

        [Fact]
        public async Task Delete_ReturnsNotFound_WhenProfileDoesNotExist()
        {
            var controller = CreateController(out _, "missing");
            var result = await controller.Delete(9999, CancellationToken.None);
            Assert.IsType<NotFoundResult>(result);
        }
    }
}
