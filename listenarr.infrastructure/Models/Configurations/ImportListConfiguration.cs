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
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Listenarr.Infrastructure.Models.Configurations
{
    /// <summary>
    /// EF fluent configuration for <see cref="ImportList"/>. Follows the established pattern:
    /// map the raw JSON column (<c>SettingsJson</c>) and ignore the typed <c>Settings</c>
    /// accessor so EF does not try to create a second column with a machine-generated name.
    /// </summary>
    public class ImportListConfiguration : IEntityTypeConfiguration<ImportList>
    {
        public void Configure(EntityTypeBuilder<ImportList> builder)
        {
            builder.HasKey(list => list.Id);

            builder.Property(list => list.Name)
                .IsRequired()
                .HasMaxLength(256);

            builder.Property(list => list.ProviderType)
                .IsRequired()
                .HasMaxLength(64);

            builder.Property(list => list.RootFolderPath)
                .HasMaxLength(1024);

            builder.Property(list => list.SettingsJson)
                .HasColumnType("TEXT")
                .IsRequired();

            builder.Property(list => list.LastError)
                .HasMaxLength(2048);

            // Typed accessor lives in the entity but is not mapped — EF would otherwise try to
            // shadow-store the Dictionary, producing a duplicate "Settings1"-like column.
            builder.Ignore(list => list.Settings);

            builder.HasIndex(list => list.Name).IsUnique();
            builder.HasIndex(list => list.LastSyncedAt);
            builder.HasIndex(list => list.IsEnabled);

            // FK to FilterProfile: SET NULL on parent delete. Deleting a user-created filter
            // profile cleanly detaches referencing lists (they continue to run, just without a
            // filter) instead of leaving dangling IDs. Seeded profiles are blocked from deletion
            // at the controller layer (409), so the SET NULL path is only exercised for
            // user-owned rows.
            builder.HasOne<FilterProfile>()
                .WithMany()
                .HasForeignKey(list => list.FilterProfileId)
                .OnDelete(DeleteBehavior.SetNull);
        }
    }
}
