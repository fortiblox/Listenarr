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
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Listenarr.Domain.Models
{
    /// <summary>
    /// A reusable collection of filtering rules applied during an import-list sync. Mirrors the
    /// <c>FilterProfile</c> dataclass in <c>goodreads_bridge/filters.py</c> (which has been
    /// validated against ~56k real Goodreads items) and adds no new semantics: the C# filter
    /// evaluator makes the same decisions as the Python reference implementation.
    /// </summary>
    /// <remarks>
    /// Fields are grouped by evaluation stage:
    /// <list type="bullet">
    ///   <item>Pre-resolve: cheap checks on (title, author) before any HTTP call.</item>
    ///   <item>Cheap post-resolve: require-ASIN sanity check after the ASIN resolver.</item>
    ///   <item>Deep post-resolve: run only if <see cref="DeepFilterEnabled"/>; performs one extra
    ///     <c>/api/v1/metadata/audible/{asin}</c> fetch per item and evaluates
    ///     abridged/runtime/language/publisher/narrator/genre/rating rules.</item>
    ///   <item>Throttling: <see cref="MaxBooksPerSync"/> caps the number of additions per run.</item>
    /// </list>
    /// String-list fields are persisted as JSON text columns to avoid EF value-converter
    /// boilerplate for every collection; the typed <c>[NotMapped]</c> accessors return
    /// <see cref="List{T}"/> for ergonomic use from the service layer.
    /// </remarks>
    public class FilterProfile
    {
        /// <summary>Primary key.</summary>
        [Key]
        public int Id { get; set; }

        /// <summary>User-facing label. Unique across all profiles.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Stable machine identifier set by the system seeder (e.g. <c>"readarr-parity"</c>).
        /// <see langword="null"/> on user-created profiles. Unique when non-null. Callers that
        /// need the canonical seeded profile look it up by slug so renaming the profile's
        /// <see cref="Name"/> does not cause a re-seed. A deleted seeded profile will be
        /// re-created on next startup — that is intentional: seeded profiles are system
        /// defaults. Users who want the seed gone should keep it but empty its rules.
        /// </summary>
        [StringLength(64)]
        public string? SeedSlug { get; set; }

        // ---- Pre-resolve ----

        /// <summary>
        /// When true, drop entries whose title matches the "series entry" pattern
        /// <c>(SeriesName, #N)</c> or common box-set keywords (Omnibus, Trilogy, etc.).
        /// Matches Readarr's <c>skipPartsAndSets</c> flag.
        /// </summary>
        public bool SkipPartsAndSets { get; set; } = true;

        /// <summary>JSON array of case-insensitive regex patterns; any match excludes the item.</summary>
        public string TitleExcludePatternsJson { get; set; } = "[]";

        /// <summary>JSON array of case-insensitive regex patterns; any match excludes the item.</summary>
        public string AuthorExcludePatternsJson { get; set; } = "[]";

        // ---- Cheap post-resolve ----

        /// <summary>
        /// When true (default), an item that cannot be resolved to an Audible ASIN is dropped
        /// rather than added with thin metadata. Set to false to let ASIN-less entries through
        /// (useful for non-audiobook-aware lists).
        /// </summary>
        public bool RequireAudibleAsin { get; set; } = true;

        // ---- Deep post-resolve ----

        /// <summary>Master switch for the deep-filter stage. When false, deep filters are skipped.</summary>
        public bool DeepFilterEnabled { get; set; }

        /// <summary>Allow abridged editions. Default false drops any item flagged <c>abridged:true</c>.</summary>
        public bool AllowAbridged { get; set; }

        /// <summary>Minimum runtime in hours (0 = no minimum).</summary>
        public double MinRuntimeHours { get; set; }

        /// <summary>Maximum runtime in hours (0 = no maximum).</summary>
        public double MaxRuntimeHours { get; set; }

        /// <summary>Earliest acceptable publication year (0 = no minimum).</summary>
        public int MinPublicationYear { get; set; }

        /// <summary>Latest acceptable publication year (0 = no maximum).</summary>
        public int MaxPublicationYear { get; set; }

        /// <summary>
        /// JSON array of language prefixes (e.g. <c>["eng"]</c>); empty = any. Compared
        /// <c>startsWith</c>-style so both <c>en</c> and <c>en-us</c> match <c>eng</c>.
        /// </summary>
        public string AllowedLanguagesJson { get; set; } = "[]";

        /// <summary>JSON array of publisher substrings; any match excludes the item.</summary>
        public string ExcludedPublishersJson { get; set; } = "[]";

        /// <summary>JSON array of narrator substrings; any match excludes the item.</summary>
        public string ExcludedNarratorsJson { get; set; } = "[]";

        /// <summary>JSON array of genre substrings; any match excludes the item.</summary>
        public string ExcludedGenresJson { get; set; } = "[]";

        /// <summary>JSON array of required genre substrings; non-empty and no match excludes the item.</summary>
        public string IncludedGenresJson { get; set; } = "[]";

        /// <summary>Minimum Audible average-rating (0 = no minimum).</summary>
        public double MinAudibleRating { get; set; }

        /// <summary>
        /// Minimum number of Audible ratings required for the average-rating check to be
        /// considered meaningful. Protects against noise from titles with a handful of 5-star
        /// ratings. 0 = no minimum. Has no effect unless <see cref="MinAudibleRating"/> is also set.
        /// </summary>
        public int MinAudibleNumRatings { get; set; }

        // ---- Throttling ----

        /// <summary>Hard cap on audiobooks added per sync run (0 = unlimited).</summary>
        public int MaxBooksPerSync { get; set; }

        /// <summary>Creation timestamp (UTC).</summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Last-updated timestamp (UTC).</summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        // ---- Typed accessors (not mapped) ----

        /// <inheritdoc cref="TitleExcludePatternsJson"/>
        [NotMapped]
        public List<string> TitleExcludePatterns
        {
            get => DeserializeStringList(TitleExcludePatternsJson);
            set => TitleExcludePatternsJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="AuthorExcludePatternsJson"/>
        [NotMapped]
        public List<string> AuthorExcludePatterns
        {
            get => DeserializeStringList(AuthorExcludePatternsJson);
            set => AuthorExcludePatternsJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="AllowedLanguagesJson"/>
        [NotMapped]
        public List<string> AllowedLanguages
        {
            get => DeserializeStringList(AllowedLanguagesJson);
            set => AllowedLanguagesJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="ExcludedPublishersJson"/>
        [NotMapped]
        public List<string> ExcludedPublishers
        {
            get => DeserializeStringList(ExcludedPublishersJson);
            set => ExcludedPublishersJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="ExcludedNarratorsJson"/>
        [NotMapped]
        public List<string> ExcludedNarrators
        {
            get => DeserializeStringList(ExcludedNarratorsJson);
            set => ExcludedNarratorsJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="ExcludedGenresJson"/>
        [NotMapped]
        public List<string> ExcludedGenres
        {
            get => DeserializeStringList(ExcludedGenresJson);
            set => ExcludedGenresJson = SerializeStringList(value);
        }

        /// <inheritdoc cref="IncludedGenresJson"/>
        [NotMapped]
        public List<string> IncludedGenres
        {
            get => DeserializeStringList(IncludedGenresJson);
            set => IncludedGenresJson = SerializeStringList(value);
        }

        private static List<string> DeserializeStringList(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<string>();
            }

            // Corrupt persisted JSON must never be silently coerced to an empty list — an empty
            // AllowedLanguages or ExcludedPublishers would widen the filter without the operator
            // knowing. Raise so the caller can decide: background sweeper isolates the bad profile
            // and logs; controllers surface a 500 with an actionable message.
            try
            {
                return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(
                    $"Filter profile contains malformed JSON list: {ex.Message}. Fix or re-save the profile.",
                    ex);
            }
        }

        private static string SerializeStringList(IEnumerable<string>? values)
        {
            return JsonSerializer.Serialize(values == null
                ? new List<string>()
                : values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList());
        }
    }
}
