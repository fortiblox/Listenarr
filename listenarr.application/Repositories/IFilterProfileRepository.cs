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
    /// <summary>Persistence contract for reusable filter profiles.</summary>
    public interface IFilterProfileRepository
    {
        /// <summary>Returns every filter profile, ordered by <see cref="FilterProfile.Name"/>.</summary>
        Task<List<FilterProfile>> GetAllAsync(CancellationToken ct = default);

        /// <summary>Returns the profile with the given id, or null if none matches.</summary>
        Task<FilterProfile?> GetByIdAsync(int id, CancellationToken ct = default);

        /// <summary>Returns the profile with the given (case-sensitive) name, or null if none matches.</summary>
        Task<FilterProfile?> GetByNameAsync(string name, CancellationToken ct = default);

        /// <summary>
        /// Returns the profile whose <see cref="FilterProfile.SeedSlug"/> matches, or null if
        /// none matches. Used by the first-startup seeder so a user-renamed profile isn't
        /// re-seeded under its old name.
        /// </summary>
        Task<FilterProfile?> GetBySeedSlugAsync(string seedSlug, CancellationToken ct = default);

        /// <summary>Insert or update.</summary>
        Task<FilterProfile> UpsertAsync(FilterProfile profile, CancellationToken ct = default);

        /// <summary>Deletes the profile. Returns true if a row was removed.</summary>
        Task<bool> DeleteAsync(int id, CancellationToken ct = default);
    }
}
