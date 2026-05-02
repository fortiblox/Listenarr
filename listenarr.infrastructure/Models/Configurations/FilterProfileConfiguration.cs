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
    /// EF fluent configuration for <see cref="FilterProfile"/>. All string-list fields are stored
    /// as raw JSON text columns; the entity exposes typed accessors (<c>[NotMapped]</c>) which
    /// are explicitly ignored here to prevent EF from shadowing them.
    /// </summary>
    public class FilterProfileConfiguration : IEntityTypeConfiguration<FilterProfile>
    {
        public void Configure(EntityTypeBuilder<FilterProfile> builder)
        {
            builder.HasKey(profile => profile.Id);

            builder.Property(profile => profile.Name)
                .IsRequired()
                .HasMaxLength(128);

            builder.Property(profile => profile.SeedSlug)
                .HasMaxLength(64);

            builder.Property(profile => profile.TitleExcludePatternsJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.AuthorExcludePatternsJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.AllowedLanguagesJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.ExcludedPublishersJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.ExcludedNarratorsJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.ExcludedGenresJson).HasColumnType("TEXT").IsRequired();
            builder.Property(profile => profile.IncludedGenresJson).HasColumnType("TEXT").IsRequired();

            // Hide the [NotMapped] accessors. They are attributed on the entity, but belt-and-braces
            // this here in case the attribute is removed later.
            builder.Ignore(profile => profile.TitleExcludePatterns);
            builder.Ignore(profile => profile.AuthorExcludePatterns);
            builder.Ignore(profile => profile.AllowedLanguages);
            builder.Ignore(profile => profile.ExcludedPublishers);
            builder.Ignore(profile => profile.ExcludedNarrators);
            builder.Ignore(profile => profile.ExcludedGenres);
            builder.Ignore(profile => profile.IncludedGenres);

            builder.HasIndex(profile => profile.Name).IsUnique();
        }
    }
}
