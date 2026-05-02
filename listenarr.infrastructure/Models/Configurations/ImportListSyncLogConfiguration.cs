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
    /// EF fluent configuration for <see cref="ImportListSyncLog"/>. An explicit (non-navigation)
    /// FK points at <see cref="ImportList"/>; deleting the parent cascades to its logs.
    /// </summary>
    public class ImportListSyncLogConfiguration : IEntityTypeConfiguration<ImportListSyncLog>
    {
        public void Configure(EntityTypeBuilder<ImportListSyncLog> builder)
        {
            builder.HasKey(log => log.Id);

            builder.Property(log => log.ErrorMessage)
                .HasMaxLength(2048);

            builder.HasIndex(log => log.ImportListId);
            builder.HasIndex(log => log.StartedAt);

            builder.HasOne<ImportList>()
                .WithMany()
                .HasForeignKey(log => log.ImportListId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
