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
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// First-startup seed for the two canonical filter profiles: <c>readarr-parity</c> (the
    /// faithful port of Readarr's defaults) and <c>audiobook-strict</c> (a tighter default for
    /// users who want deep-filtered imports).
    /// </summary>
    /// <remarks>
    /// Idempotent and rename-safe. Each seeded profile carries a stable
    /// <see cref="FilterProfile.SeedSlug"/> set on initial insert; subsequent startups look up
    /// the profile by slug, so renaming the visible <c>Name</c> does NOT cause a re-seed under
    /// the old name. If an operator deletes a seeded profile entirely, it is re-created on the
    /// next startup — seeded profiles are system defaults that are expected to exist. Operators
    /// who want the seed to "go away" should keep the row and empty its rules (or leave
    /// <c>DeepFilterEnabled=false</c>), which is a no-op.
    /// </remarks>
    public static class FilterProfileSeeder
    {
        /// <summary>Stable slug for the Readarr-parity seeded profile.</summary>
        public const string ReadarrParitySlug = "readarr-parity";

        /// <summary>Stable slug for the audiobook-strict seeded profile.</summary>
        public const string AudiobookStrictSlug = "audiobook-strict";

        public static async Task EnsureSeededAsync(
            IFilterProfileRepository repository,
            ILogger? logger = null,
            CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(repository);

            await SeedOneAsync(repository, BuildReadarrParity(), logger, ct).ConfigureAwait(false);
            await SeedOneAsync(repository, BuildAudiobookStrict(), logger, ct).ConfigureAwait(false);
        }

        private static async Task SeedOneAsync(
            IFilterProfileRepository repository,
            FilterProfile candidate,
            ILogger? logger,
            CancellationToken ct)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(candidate.SeedSlug);

            var existing = await repository.GetBySeedSlugAsync(candidate.SeedSlug!, ct).ConfigureAwait(false);
            if (existing != null)
            {
                // User may have renamed it — that's fine; we looked up by slug so we won't
                // re-create it under the seeded name.
                return;
            }

            // Defend against a Name collision from an older install that seeded by name before
            // slugs existed. If a profile with the seeded Name exists without a slug, claim it
            // by setting the slug rather than inserting a duplicate.
            var byName = await repository.GetByNameAsync(candidate.Name, ct).ConfigureAwait(false);
            if (byName != null && string.IsNullOrWhiteSpace(byName.SeedSlug))
            {
                byName.SeedSlug = candidate.SeedSlug;
                await repository.UpsertAsync(byName, ct).ConfigureAwait(false);
                logger?.LogInformation(
                    "[Startup] Claimed existing filter profile '{Name}' as seeded slug '{Slug}'",
                    byName.Name, candidate.SeedSlug);
                return;
            }

            await repository.UpsertAsync(candidate, ct).ConfigureAwait(false);
            logger?.LogInformation(
                "[Startup] Seeded filter profile '{Name}' (slug={Slug})",
                candidate.Name, candidate.SeedSlug);
        }

        private static FilterProfile BuildReadarrParity()
        {
            return new FilterProfile
            {
                Name = FilterProfilesController.ReadarrParityName,
                SeedSlug = ReadarrParitySlug,
                SkipPartsAndSets = true,
                RequireAudibleAsin = true,
                // All other fields defaulted — matches the Readarr "skip parts & sets + require ASIN"
                // behaviour noted in the porting plan §10.
            };
        }

        private static FilterProfile BuildAudiobookStrict()
        {
            var profile = new FilterProfile
            {
                Name = FilterProfilesController.AudiobookStrictName,
                SeedSlug = AudiobookStrictSlug,
                SkipPartsAndSets = true,
                RequireAudibleAsin = true,
                DeepFilterEnabled = true,
                AllowAbridged = false,
                MinRuntimeHours = 1,
                MaxBooksPerSync = 500,
                MinAudibleRating = 3.5,
                // Require a non-trivial sample size so a 5.0-average book with three ratings
                // doesn't sneak past the quality bar. 50 is the same threshold filters.py uses.
                MinAudibleNumRatings = 50,
            };
            profile.AllowedLanguages = new List<string> { "eng" };
            return profile;
        }
    }
}
