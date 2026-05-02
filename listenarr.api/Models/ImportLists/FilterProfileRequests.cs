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
using System.ComponentModel.DataAnnotations;

namespace Listenarr.Api.Models.ImportLists
{
    /// <summary>
    /// Shared shape between <see cref="CreateFilterProfileRequest"/> and
    /// <see cref="UpdateFilterProfileRequest"/> so the controller can apply either payload with
    /// one copy of the field-mapping logic. Inheritance is deliberately avoided — both DTOs are
    /// sealed and free to diverge (e.g. if update ever needs to expose an immutable field).
    /// </summary>
    public interface IFilterProfileRequest
    {
        string Name { get; }
        bool SkipPartsAndSets { get; }
        List<string> TitleExcludePatterns { get; }
        List<string> AuthorExcludePatterns { get; }
        bool RequireAudibleAsin { get; }
        bool DeepFilterEnabled { get; }
        bool AllowAbridged { get; }
        double MinRuntimeHours { get; }
        double MaxRuntimeHours { get; }
        int MinPublicationYear { get; }
        int MaxPublicationYear { get; }
        List<string> AllowedLanguages { get; }
        List<string> ExcludedPublishers { get; }
        List<string> ExcludedNarrators { get; }
        List<string> ExcludedGenres { get; }
        List<string> IncludedGenres { get; }
        double MinAudibleRating { get; }
        int MinAudibleNumRatings { get; }
        int MaxBooksPerSync { get; }
    }

    /// <summary>Create payload for <c>POST /api/v1/filterprofile</c>.</summary>
    public sealed class CreateFilterProfileRequest : IFilterProfileRequest
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(128, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        public bool SkipPartsAndSets { get; set; } = true;
        public List<string> TitleExcludePatterns { get; set; } = new();
        public List<string> AuthorExcludePatterns { get; set; } = new();
        public bool RequireAudibleAsin { get; set; } = true;
        public bool DeepFilterEnabled { get; set; }
        public bool AllowAbridged { get; set; }

        [Range(0.0, 10000.0)]
        public double MinRuntimeHours { get; set; }

        [Range(0.0, 10000.0)]
        public double MaxRuntimeHours { get; set; }

        [Range(0, 9999)]
        public int MinPublicationYear { get; set; }

        [Range(0, 9999)]
        public int MaxPublicationYear { get; set; }

        public List<string> AllowedLanguages { get; set; } = new();
        public List<string> ExcludedPublishers { get; set; } = new();
        public List<string> ExcludedNarrators { get; set; } = new();
        public List<string> ExcludedGenres { get; set; } = new();
        public List<string> IncludedGenres { get; set; } = new();

        [Range(0.0, 5.0)]
        public double MinAudibleRating { get; set; }

        [Range(0, int.MaxValue)]
        public int MinAudibleNumRatings { get; set; }

        [Range(0, int.MaxValue)]
        public int MaxBooksPerSync { get; set; }
    }

    /// <summary>
    /// Update payload for <c>PUT /api/v1/filterprofile/{id}</c>. Mirrors
    /// <see cref="CreateFilterProfileRequest"/> exactly — kept as a sealed sibling (not a
    /// derived type) to match the <see cref="CreateImportListRequest"/> /
    /// <see cref="UpdateImportListRequest"/> style and to keep both DTOs freely extensible in
    /// future without cross-contaminating create vs. update behaviour.
    /// </summary>
    public sealed class UpdateFilterProfileRequest : IFilterProfileRequest
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(128, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        public bool SkipPartsAndSets { get; set; } = true;
        public List<string> TitleExcludePatterns { get; set; } = new();
        public List<string> AuthorExcludePatterns { get; set; } = new();
        public bool RequireAudibleAsin { get; set; } = true;
        public bool DeepFilterEnabled { get; set; }
        public bool AllowAbridged { get; set; }

        [Range(0.0, 10000.0)]
        public double MinRuntimeHours { get; set; }

        [Range(0.0, 10000.0)]
        public double MaxRuntimeHours { get; set; }

        [Range(0, 9999)]
        public int MinPublicationYear { get; set; }

        [Range(0, 9999)]
        public int MaxPublicationYear { get; set; }

        public List<string> AllowedLanguages { get; set; } = new();
        public List<string> ExcludedPublishers { get; set; } = new();
        public List<string> ExcludedNarrators { get; set; } = new();
        public List<string> ExcludedGenres { get; set; } = new();
        public List<string> IncludedGenres { get; set; } = new();

        [Range(0.0, 5.0)]
        public double MinAudibleRating { get; set; }

        [Range(0, int.MaxValue)]
        public int MinAudibleNumRatings { get; set; }

        [Range(0, int.MaxValue)]
        public int MaxBooksPerSync { get; set; }
    }

    /// <summary>Response DTO for the <c>/filterprofile</c> read endpoints.</summary>
    public sealed class FilterProfileResponse
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Stable slug set by the first-startup seeder (e.g. <c>"readarr-parity"</c>).
        /// <see langword="null"/> on user-created profiles. UI can use this to flag a profile
        /// as system-seeded.
        /// </summary>
        public string? SeedSlug { get; set; }

        public bool SkipPartsAndSets { get; set; }
        public List<string> TitleExcludePatterns { get; set; } = new();
        public List<string> AuthorExcludePatterns { get; set; } = new();
        public bool RequireAudibleAsin { get; set; }
        public bool DeepFilterEnabled { get; set; }
        public bool AllowAbridged { get; set; }
        public double MinRuntimeHours { get; set; }
        public double MaxRuntimeHours { get; set; }
        public int MinPublicationYear { get; set; }
        public int MaxPublicationYear { get; set; }
        public List<string> AllowedLanguages { get; set; } = new();
        public List<string> ExcludedPublishers { get; set; } = new();
        public List<string> ExcludedNarrators { get; set; } = new();
        public List<string> ExcludedGenres { get; set; } = new();
        public List<string> IncludedGenres { get; set; } = new();
        public double MinAudibleRating { get; set; }
        public int MinAudibleNumRatings { get; set; }
        public int MaxBooksPerSync { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }
}
