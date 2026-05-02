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
    /// <inheritdoc cref="IFilterProfileRepository"/>
    public class EfFilterProfileRepository : IFilterProfileRepository
    {
        private readonly ListenArrDbContext _db;

        public EfFilterProfileRepository(ListenArrDbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        public async Task<List<FilterProfile>> GetAllAsync(CancellationToken ct = default)
        {
            return await _db.FilterProfiles
                .AsNoTracking()
                .OrderBy(profile => profile.Name)
                .ToListAsync(ct);
        }

        public async Task<FilterProfile?> GetByIdAsync(int id, CancellationToken ct = default)
        {
            return await _db.FilterProfiles.FindAsync(new object[] { id }, ct);
        }

        public async Task<FilterProfile?> GetByNameAsync(string name, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            return await _db.FilterProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(profile => profile.Name == name, ct);
        }

        public async Task<FilterProfile?> GetBySeedSlugAsync(string seedSlug, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(seedSlug))
            {
                return null;
            }

            return await _db.FilterProfiles
                .AsNoTracking()
                .FirstOrDefaultAsync(profile => profile.SeedSlug == seedSlug, ct);
        }

        public async Task<FilterProfile> UpsertAsync(FilterProfile profile, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(profile);

            var existing = profile.Id > 0
                ? await _db.FilterProfiles.FindAsync(new object[] { profile.Id }, ct)
                : null;

            if (existing == null)
            {
                profile.CreatedAt = profile.UpdatedAt = DateTime.UtcNow;
                _db.FilterProfiles.Add(profile);
                await _db.SaveChangesAsync(ct);
                return profile;
            }

            profile.CreatedAt = existing.CreatedAt;
            profile.UpdatedAt = DateTime.UtcNow;
            _db.Entry(existing).CurrentValues.SetValues(profile);
            await _db.SaveChangesAsync(ct);
            return existing;
        }

        public async Task<bool> DeleteAsync(int id, CancellationToken ct = default)
        {
            var entity = await _db.FilterProfiles.FindAsync(new object[] { id }, ct);
            if (entity == null)
            {
                return false;
            }

            _db.FilterProfiles.Remove(entity);
            await _db.SaveChangesAsync(ct);
            return true;
        }
    }
}
