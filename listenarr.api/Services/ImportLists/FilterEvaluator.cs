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
using System.Globalization;
using System.Text.RegularExpressions;
using Listenarr.Domain.Models;

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Three-stage filter evaluator, a line-for-line port of
    /// <c>goodreads_bridge/filters.py</c> (validated against 56k real Goodreads items with zero
    /// known disagreements). Stateless; callers should wrap a profile in
    /// <see cref="CompiledFilterProfile"/> to avoid recompiling regexes on the hot path.
    /// </summary>
    public static class FilterEvaluator
    {
        /// <summary>
        /// Matches a Goodreads-style series-entry title suffix, e.g. <c>"The Fellowship of the Ring (The Lord of the Rings, #1)"</c>.
        /// The trailing <c>(..., #N)</c> group is the canonical "series entry" signal Readarr keys on for <c>skipPartsAndSets</c>.
        /// </summary>
        private static readonly Regex SeriesNumberPattern = new(
            @"\(\s*[^)]+?,\s*#\s*\d+\s*\)\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Matches common boxed-set / omnibus phrasing anywhere in a title.</summary>
        private static readonly Regex BoxedSetPattern = new(
            @"\b(boxed\s*set|box\s*set|omnibus|collection|complete\s*series|trilogy|tetralogy|pentalogy|hexalogy|\d+\s*-?\s*books?\s*in\s*one)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex YearPattern = new(
            @"(\d{4})",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Cheap, pre-resolve stage: evaluates title/author regexes and the "series entry /
        /// boxed set" heuristic. Should be called on every raw <see cref="ImportListItem"/>
        /// before any HTTP work.
        /// </summary>
        public static FilterDecision CheckPreResolve(ImportListItem item, CompiledFilterProfile profile)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(profile);

            var title = item.Title ?? string.Empty;
            var author = item.Author ?? string.Empty;

            if (profile.Profile.SkipPartsAndSets)
            {
                if (SeriesNumberPattern.IsMatch(title))
                {
                    return FilterDecision.Fail($"series-entry title: '{title}'");
                }

                if (BoxedSetPattern.IsMatch(title))
                {
                    return FilterDecision.Fail($"boxed-set title: '{title}'");
                }
            }

            foreach (var pattern in profile.TitleExcludePatterns)
            {
                if (pattern.IsMatch(title))
                {
                    return FilterDecision.Fail($"title matched '{pattern}'");
                }
            }

            foreach (var pattern in profile.AuthorExcludePatterns)
            {
                if (pattern.IsMatch(author))
                {
                    return FilterDecision.Fail($"author matched '{pattern}'");
                }
            }

            return FilterDecision.Pass();
        }

        /// <summary>
        /// Cheap post-resolve stage: only checks <see cref="FilterProfile.RequireAudibleAsin"/>
        /// so the sync service can short-circuit before fetching full metadata.
        /// </summary>
        public static FilterDecision CheckPostResolveCheap(ResolvedImportListItem resolved, CompiledFilterProfile profile)
        {
            ArgumentNullException.ThrowIfNull(resolved);
            ArgumentNullException.ThrowIfNull(profile);

            if (profile.Profile.RequireAudibleAsin && string.IsNullOrWhiteSpace(resolved.Asin))
            {
                return FilterDecision.Fail("no Audible ASIN resolved");
            }

            return FilterDecision.Pass();
        }

        /// <summary>
        /// Deep post-resolve stage: evaluates the full set of metadata-driven filters (abridged,
        /// runtime, year, language, publisher, narrator, genre, rating). Requires a freshly
        /// fetched <see cref="AudibleBookMetadata"/>. Only called if <see cref="NeedsDeepMetadata"/>
        /// returns true.
        /// </summary>
        public static FilterDecision CheckDeep(AudibleBookMetadata metadata, CompiledFilterProfile profile)
        {
            ArgumentNullException.ThrowIfNull(metadata);
            ArgumentNullException.ThrowIfNull(profile);

            var p = profile.Profile;

            if (!p.AllowAbridged && metadata.Abridged)
            {
                return FilterDecision.Fail("abridged not allowed");
            }

            // Runtime is carried in minutes (Audible convention); compare in hours.
            if (metadata.Runtime.HasValue && (p.MinRuntimeHours > 0 || p.MaxRuntimeHours > 0))
            {
                var hours = metadata.Runtime.Value / 60.0;
                if (p.MinRuntimeHours > 0 && hours < p.MinRuntimeHours)
                {
                    return FilterDecision.Fail(
                        $"runtime {hours.ToString("F1", CultureInfo.InvariantCulture)}h < min {p.MinRuntimeHours}h");
                }

                if (p.MaxRuntimeHours > 0 && hours > p.MaxRuntimeHours)
                {
                    return FilterDecision.Fail(
                        $"runtime {hours.ToString("F1", CultureInfo.InvariantCulture)}h > max {p.MaxRuntimeHours}h");
                }
            }

            // Publication year — accept either PublishedDate or PublishYear; extract first 4 digits.
            if (p.MinPublicationYear > 0 || p.MaxPublicationYear > 0)
            {
                var yearSource = !string.IsNullOrWhiteSpace(metadata.PublishedDate)
                    ? metadata.PublishedDate
                    : metadata.PublishYear;

                if (!string.IsNullOrWhiteSpace(yearSource))
                {
                    var match = YearPattern.Match(yearSource);
                    if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
                    {
                        if (p.MinPublicationYear > 0 && year < p.MinPublicationYear)
                        {
                            return FilterDecision.Fail($"year {year} < min {p.MinPublicationYear}");
                        }

                        if (p.MaxPublicationYear > 0 && year > p.MaxPublicationYear)
                        {
                            return FilterDecision.Fail($"year {year} > max {p.MaxPublicationYear}");
                        }
                    }
                }
            }

            // Language prefix match — one-way `metadata.startsWith(allowed)` to mirror filters.py.
            // i.e. allowed='eng' matches metadata 'english' or 'eng-us'; allowed='en' matches
            // metadata 'en-us' as well. Readarr/Python convention.
            if (profile.AllowedLanguages.Count > 0)
            {
                var lang = (metadata.Language ?? string.Empty).Trim().ToLowerInvariant();
                if (!string.IsNullOrEmpty(lang))
                {
                    var matched = profile.AllowedLanguages.Any(a => lang.StartsWith(a, StringComparison.Ordinal));
                    if (!matched)
                    {
                        return FilterDecision.Fail(
                            $"language '{lang}' not in [{string.Join(", ", profile.AllowedLanguages)}]");
                    }
                }
            }

            if (profile.ExcludedPublishers.Count > 0 && !string.IsNullOrWhiteSpace(metadata.Publisher))
            {
                var pub = metadata.Publisher.ToLowerInvariant();
                foreach (var excl in profile.ExcludedPublishers)
                {
                    if (pub.Contains(excl, StringComparison.Ordinal))
                    {
                        return FilterDecision.Fail($"publisher excluded: '{metadata.Publisher}'");
                    }
                }
            }

            if (profile.ExcludedNarrators.Count > 0 && metadata.Narrators != null)
            {
                var narrators = metadata.Narrators
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n.ToLowerInvariant())
                    .ToList();
                foreach (var excl in profile.ExcludedNarrators)
                {
                    if (narrators.Any(n => n.Contains(excl, StringComparison.Ordinal)))
                    {
                        return FilterDecision.Fail($"narrator excluded: '{excl}'");
                    }
                }
            }

            // Genre handling — accepts both explicit Genres list and Tags fallback.
            var genresLower = new List<string>();
            if (metadata.Genres != null)
            {
                genresLower.AddRange(metadata.Genres
                    .Where(g => !string.IsNullOrWhiteSpace(g))
                    .Select(g => g.ToLowerInvariant()));
            }
            if (metadata.Tags != null)
            {
                genresLower.AddRange(metadata.Tags
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.ToLowerInvariant()));
            }

            if (profile.ExcludedGenres.Count > 0)
            {
                foreach (var excl in profile.ExcludedGenres)
                {
                    if (genresLower.Any(g => g.Contains(excl, StringComparison.Ordinal)))
                    {
                        return FilterDecision.Fail($"genre excluded: '{excl}'");
                    }
                }
            }

            if (profile.IncludedGenres.Count > 0)
            {
                // Mirror filters.py: if no genres published AND an include list is set, pass
                // (the genre filter only rejects when genres are present but none match).
                if (genresLower.Count > 0)
                {
                    var matched = genresLower.Any(g =>
                        profile.IncludedGenres.Any(incl => g.Contains(incl, StringComparison.Ordinal)));
                    if (!matched)
                    {
                        return FilterDecision.Fail(
                            $"no included genre matched: wanted one of [{string.Join(", ", profile.IncludedGenres)}]");
                    }
                }
            }

            if (p.MinAudibleRating > 0 || p.MinAudibleNumRatings > 0)
            {
                // A profile asked to gate on rating. If Audible didn't return rating data
                // (new/unreviewed title, regional catalog without rating fields), fail the item
                // rather than silently passing — the operator explicitly opted into rating-based
                // filtering and a missing signal is not equivalent to "meets the bar".
                if (!metadata.AverageRating.HasValue)
                {
                    return FilterDecision.Fail("no Audible rating data");
                }

                if (p.MinAudibleNumRatings > 0 && (metadata.NumRatings ?? 0) < p.MinAudibleNumRatings)
                {
                    return FilterDecision.Fail(
                        $"rating sample {(metadata.NumRatings ?? 0)} < min {p.MinAudibleNumRatings}");
                }

                if (p.MinAudibleRating > 0 && metadata.AverageRating.Value < p.MinAudibleRating)
                {
                    return FilterDecision.Fail(
                        $"rating {metadata.AverageRating.Value.ToString("F2", CultureInfo.InvariantCulture)} < min {p.MinAudibleRating.ToString("F2", CultureInfo.InvariantCulture)}");
                }
            }

            return FilterDecision.Pass();
        }

        /// <summary>
        /// True iff evaluating the deep filter would consume the metadata beyond the cheap
        /// checks. Lets the sync service skip a per-item Audible metadata fetch when the profile
        /// has only pre-resolve + ASIN requirements configured.
        /// </summary>
        public static bool NeedsDeepMetadata(FilterProfile profile)
        {
            ArgumentNullException.ThrowIfNull(profile);

            if (!profile.DeepFilterEnabled)
            {
                return false;
            }

            return !profile.AllowAbridged
                || profile.MinRuntimeHours > 0
                || profile.MaxRuntimeHours > 0
                || profile.MinPublicationYear > 0
                || profile.MaxPublicationYear > 0
                || profile.AllowedLanguages.Count > 0
                || profile.ExcludedPublishers.Count > 0
                || profile.ExcludedNarrators.Count > 0
                || profile.ExcludedGenres.Count > 0
                || profile.IncludedGenres.Count > 0
                || profile.MinAudibleRating > 0
                || profile.MinAudibleNumRatings > 0;
        }

        /// <summary>
        /// Compile-tests each pattern using the same regex options <see cref="CompiledFilterProfile"/>
        /// applies at runtime. Returns a list of (index, pattern, error) tuples for any pattern
        /// the .NET regex engine refuses; an empty list means every pattern parses cleanly.
        /// Controllers call this at save-time so a malformed pattern never reaches the sync hot
        /// path, where a silent drop would widen the filter without the operator's knowledge.
        /// </summary>
        public static IReadOnlyList<(int Index, string Pattern, string Error)> ValidatePatterns(IEnumerable<string> patterns)
        {
            ArgumentNullException.ThrowIfNull(patterns);

            const RegexOptions options =
                RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

            var errors = new List<(int, string, string)>();
            var idx = 0;
            foreach (var pattern in patterns)
            {
                if (!string.IsNullOrWhiteSpace(pattern))
                {
                    try
                    {
                        _ = new Regex(pattern, options);
                    }
                    catch (ArgumentException ex)
                    {
                        errors.Add((idx, pattern, ex.Message));
                    }
                }

                idx++;
            }

            return errors;
        }
    }

    /// <summary>
    /// Wraps a <see cref="FilterProfile"/> with its compiled regex collections and cached
    /// string-list copies so the sync service (which evaluates thousands of items in a single
    /// run) doesn't recompile patterns or re-deserialize the profile's JSON columns on every call.
    /// </summary>
    public sealed class CompiledFilterProfile
    {
        /// <summary>Default common regex options used for all user patterns: case-insensitive, compiled.</summary>
        private const RegexOptions DefaultOptions =
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

        /// <summary>Underlying filter profile — exposed so evaluators can read non-regex fields.</summary>
        public FilterProfile Profile { get; }

        /// <summary>Compiled title-exclude patterns. Invalid patterns throw — save-time validation rejects them.</summary>
        public IReadOnlyList<Regex> TitleExcludePatterns { get; }

        /// <summary>Compiled author-exclude patterns. Invalid patterns throw — save-time validation rejects them.</summary>
        public IReadOnlyList<Regex> AuthorExcludePatterns { get; }

        /// <summary>Cached allowed-language list (lower-case) to avoid per-item JSON deserialization.</summary>
        public IReadOnlyList<string> AllowedLanguages { get; }

        /// <summary>Cached excluded-publisher list (lower-case).</summary>
        public IReadOnlyList<string> ExcludedPublishers { get; }

        /// <summary>Cached excluded-narrator list (lower-case).</summary>
        public IReadOnlyList<string> ExcludedNarrators { get; }

        /// <summary>Cached excluded-genre list (lower-case).</summary>
        public IReadOnlyList<string> ExcludedGenres { get; }

        /// <summary>Cached included-genre list (lower-case).</summary>
        public IReadOnlyList<string> IncludedGenres { get; }

        public CompiledFilterProfile(FilterProfile profile)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            TitleExcludePatterns = Compile(profile.TitleExcludePatterns);
            AuthorExcludePatterns = Compile(profile.AuthorExcludePatterns);
            AllowedLanguages = ToLower(profile.AllowedLanguages);
            ExcludedPublishers = ToLower(profile.ExcludedPublishers);
            ExcludedNarrators = ToLower(profile.ExcludedNarrators);
            ExcludedGenres = ToLower(profile.ExcludedGenres);
            IncludedGenres = ToLower(profile.IncludedGenres);
        }

        private static IReadOnlyList<string> ToLower(IEnumerable<string> source)
        {
            return source
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.ToLowerInvariant())
                .ToList();
        }

        private static IReadOnlyList<Regex> Compile(IEnumerable<string> patterns)
        {
            var list = new List<Regex>();
            foreach (var pattern in patterns)
            {
                if (string.IsNullOrWhiteSpace(pattern))
                {
                    continue;
                }

                // Save-time validation (FilterProfilesController) rejects invalid patterns, so
                // reaching an ArgumentException here means the database has been edited
                // out-of-band. Surface it — a silent drop would widen the filter unexpectedly.
                list.Add(new Regex(pattern, DefaultOptions));
            }

            return list;
        }

    }
}
