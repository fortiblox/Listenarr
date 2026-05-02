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
using Listenarr.Api.Services.ImportLists;
using Listenarr.Domain.Models;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    /// <summary>
    /// Parity tests for <see cref="FilterEvaluator"/>. Each test case mirrors a corresponding
    /// assertion in <c>goodreads_bridge/tests/test_filters.py</c>. If the Python tests ever grow
    /// a new assertion, mirror it here so the two implementations don't drift.
    /// </summary>
    public class FilterEvaluatorTests
    {
        private static CompiledFilterProfile MakeProfile(Action<FilterProfile>? configure = null)
        {
            var profile = new FilterProfile { Name = "test" };
            configure?.Invoke(profile);
            return new CompiledFilterProfile(profile);
        }

        // -------------------------------------------------------------------------
        // Pre-resolve
        // -------------------------------------------------------------------------

        [Fact]
        public void CheckPreResolve_SkipsSeriesEntry_WhenSkipPartsAndSetsEnabled()
        {
            var profile = MakeProfile();
            var item = new ImportListItem { Title = "The Fellowship of the Ring (The Lord of the Rings, #1)", Author = "Tolkien" };
            var decision = FilterEvaluator.CheckPreResolve(item, profile);
            Assert.False(decision.Passed);
            Assert.Contains("series-entry", decision.Reason!);
        }

        [Fact]
        public void CheckPreResolve_SkipsBoxedSet_WhenSkipPartsAndSetsEnabled()
        {
            var profile = MakeProfile();
            var cases = new[]
            {
                "The Complete Dune Omnibus",
                "Mistborn Trilogy",
                "Harry Potter Boxed Set",
                "5 Books in One"
            };

            foreach (var title in cases)
            {
                var item = new ImportListItem { Title = title, Author = "Someone" };
                var decision = FilterEvaluator.CheckPreResolve(item, profile);
                Assert.False(decision.Passed);
                Assert.Contains("boxed-set", decision.Reason!);
            }
        }

        [Fact]
        public void CheckPreResolve_AllowsSeriesEntry_WhenFlagDisabled()
        {
            var profile = MakeProfile(p => p.SkipPartsAndSets = false);
            var item = new ImportListItem { Title = "The Fellowship of the Ring (The Lord of the Rings, #1)", Author = "Tolkien" };
            var decision = FilterEvaluator.CheckPreResolve(item, profile);
            Assert.True(decision.Passed);
        }

        [Fact]
        public void CheckPreResolve_AppliesTitleExcludePatterns()
        {
            var profile = MakeProfile(p => p.TitleExcludePatterns = new List<string> { "^sample " });
            var item = new ImportListItem { Title = "Sample Book", Author = "Author" };
            var decision = FilterEvaluator.CheckPreResolve(item, profile);
            Assert.False(decision.Passed);
        }

        [Fact]
        public void CheckPreResolve_AppliesAuthorExcludePatterns()
        {
            var profile = MakeProfile(p => p.AuthorExcludePatterns = new List<string> { @"^john " });
            var item = new ImportListItem { Title = "Book", Author = "John Smith" };
            var decision = FilterEvaluator.CheckPreResolve(item, profile);
            Assert.False(decision.Passed);
        }

        [Fact]
        public void CompiledFilterProfile_ThrowsOnMalformedRegex()
        {
            // Save-time validation (FilterProfilesController) rejects invalid patterns. If a bad
            // pattern reaches CompiledFilterProfile, it means the DB was edited out-of-band —
            // silently dropping would widen the filter, so we surface it instead. The regex
            // engine throws RegexParseException which derives from ArgumentException; we accept
            // either so the assertion survives runtime changes to the derived type.
            var profile = new FilterProfile
            {
                Name = "bad",
                TitleExcludePatterns = new List<string> { "[" }
            };
            Assert.ThrowsAny<ArgumentException>(() => new CompiledFilterProfile(profile));
        }

        [Fact]
        public void ValidatePatterns_ReturnsEmpty_ForAllValidPatterns()
        {
            var errors = FilterEvaluator.ValidatePatterns(new[] { @"^sample ", @"^john " });
            Assert.Empty(errors);
        }

        [Fact]
        public void ValidatePatterns_ReportsEachInvalidPatternWithIndex()
        {
            var errors = FilterEvaluator.ValidatePatterns(new[] { "valid", "[", "(" });
            Assert.Equal(2, errors.Count);
            Assert.Equal(1, errors[0].Index);
            Assert.Equal("[", errors[0].Pattern);
            Assert.Equal(2, errors[1].Index);
            Assert.Equal("(", errors[1].Pattern);
        }

        // -------------------------------------------------------------------------
        // Cheap post-resolve
        // -------------------------------------------------------------------------

        [Fact]
        public void CheckPostResolveCheap_RejectsMissingAsin_WhenRequired()
        {
            var profile = MakeProfile(); // RequireAudibleAsin defaults true
            var resolved = new ResolvedImportListItem { Source = new ImportListItem { Title = "Book" }, Asin = null };
            var decision = FilterEvaluator.CheckPostResolveCheap(resolved, profile);
            Assert.False(decision.Passed);
            Assert.Contains("ASIN", decision.Reason!);
        }

        [Fact]
        public void CheckPostResolveCheap_AllowsMissingAsin_WhenDisabled()
        {
            var profile = MakeProfile(p => p.RequireAudibleAsin = false);
            var resolved = new ResolvedImportListItem { Source = new ImportListItem { Title = "Book" }, Asin = null };
            var decision = FilterEvaluator.CheckPostResolveCheap(resolved, profile);
            Assert.True(decision.Passed);
        }

        // -------------------------------------------------------------------------
        // Deep
        // -------------------------------------------------------------------------

        [Fact]
        public void CheckDeep_RejectsAbridged_ByDefault()
        {
            var profile = MakeProfile(p => p.DeepFilterEnabled = true);
            var meta = new AudibleBookMetadata { Abridged = true };
            var decision = FilterEvaluator.CheckDeep(meta, profile);
            Assert.False(decision.Passed);
        }

        [Fact]
        public void CheckDeep_AcceptsAbridged_WhenAllowed()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
            });
            var meta = new AudibleBookMetadata { Abridged = true };
            var decision = FilterEvaluator.CheckDeep(meta, profile);
            Assert.True(decision.Passed);
        }

        [Fact]
        public void CheckDeep_EnforcesRuntimeBounds()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinRuntimeHours = 4;
                p.MaxRuntimeHours = 20;
            });

            var tooShort = new AudibleBookMetadata { Runtime = 60 }; // 1 hour
            Assert.False(FilterEvaluator.CheckDeep(tooShort, profile).Passed);

            var tooLong = new AudibleBookMetadata { Runtime = 60 * 30 }; // 30 hours
            Assert.False(FilterEvaluator.CheckDeep(tooLong, profile).Passed);

            var justRight = new AudibleBookMetadata { Runtime = 60 * 10 }; // 10 hours
            Assert.True(FilterEvaluator.CheckDeep(justRight, profile).Passed);
        }

        [Fact]
        public void CheckDeep_EnforcesPublicationYearBounds()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinPublicationYear = 2000;
                p.MaxPublicationYear = 2020;
            });

            var tooOld = new AudibleBookMetadata { PublishedDate = "1995-01-01" };
            Assert.False(FilterEvaluator.CheckDeep(tooOld, profile).Passed);

            var tooNew = new AudibleBookMetadata { PublishedDate = "2025-08-10" };
            Assert.False(FilterEvaluator.CheckDeep(tooNew, profile).Passed);

            var ok = new AudibleBookMetadata { PublishedDate = "2010-02-10" };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        [Fact]
        public void CheckDeep_EnforcesAllowedLanguagePrefix()
        {
            // Python reference semantics (filters.py): one-way `metadata.startswith(allowed)`.
            // Keep identical behaviour here — users choosing "en" cover both "english" and "en-us".
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.AllowedLanguages = new List<string> { "en" };
            });

            var english = new AudibleBookMetadata { Language = "english" };
            Assert.True(FilterEvaluator.CheckDeep(english, profile).Passed);

            var enUs = new AudibleBookMetadata { Language = "en-us" };
            Assert.True(FilterEvaluator.CheckDeep(enUs, profile).Passed);

            var german = new AudibleBookMetadata { Language = "german" };
            Assert.False(FilterEvaluator.CheckDeep(german, profile).Passed);
        }

        [Fact]
        public void CheckDeep_ExcludesPublisher()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.ExcludedPublishers = new List<string> { "Dramatic" };
            });

            var excluded = new AudibleBookMetadata { Publisher = "Dramatic Audio" };
            Assert.False(FilterEvaluator.CheckDeep(excluded, profile).Passed);

            var ok = new AudibleBookMetadata { Publisher = "Penguin Audio" };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        [Fact]
        public void CheckDeep_ExcludesNarrator()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.ExcludedNarrators = new List<string> { "smith" };
            });

            var excluded = new AudibleBookMetadata { Narrators = new List<string> { "Jane Smith", "Bob Jones" } };
            Assert.False(FilterEvaluator.CheckDeep(excluded, profile).Passed);

            var ok = new AudibleBookMetadata { Narrators = new List<string> { "Bob Jones" } };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        [Fact]
        public void CheckDeep_ExcludesGenre()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.ExcludedGenres = new List<string> { "romance" };
            });

            var excluded = new AudibleBookMetadata { Genres = new List<string> { "Fiction", "Romance" } };
            Assert.False(FilterEvaluator.CheckDeep(excluded, profile).Passed);

            var ok = new AudibleBookMetadata { Genres = new List<string> { "Fiction", "Mystery" } };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        [Fact]
        public void CheckDeep_RequiresIncludedGenre_WhenSet()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.IncludedGenres = new List<string> { "science fiction" };
            });

            var ok = new AudibleBookMetadata { Genres = new List<string> { "Science Fiction & Fantasy" } };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);

            var rejected = new AudibleBookMetadata { Genres = new List<string> { "History" } };
            Assert.False(FilterEvaluator.CheckDeep(rejected, profile).Passed);
        }

        [Fact]
        public void CheckDeep_SkipsIncludedGenre_WhenNoGenresPresent()
        {
            // Mirror filters.py: "if glow and not any..." — the include list only rejects when
            // genres are present but none match.
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.IncludedGenres = new List<string> { "science fiction" };
            });

            var ok = new AudibleBookMetadata { Genres = null };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        // -------------------------------------------------------------------------
        // Audible rating — real evaluation, no silent pass
        // -------------------------------------------------------------------------

        [Fact]
        public void CheckDeep_FailsItem_WhenRatingRequired_ButAudibleReturnedNone()
        {
            // Operator explicitly opted into rating gating. Missing data must fail, not pass —
            // the whole point of the AAAA fix is that "no rating" ≠ "meets the bar".
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleRating = 4.0;
            });

            var noRating = new AudibleBookMetadata { AverageRating = null, NumRatings = null };
            var decision = FilterEvaluator.CheckDeep(noRating, profile);
            Assert.False(decision.Passed);
            Assert.Contains("no Audible rating data", decision.Reason!);
        }

        [Fact]
        public void CheckDeep_FailsItem_WhenRatingBelowMinimum()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleRating = 4.0;
            });

            var weak = new AudibleBookMetadata { AverageRating = 3.5, NumRatings = 10_000 };
            Assert.False(FilterEvaluator.CheckDeep(weak, profile).Passed);
        }

        [Fact]
        public void CheckDeep_PassesItem_WhenRatingMeetsMinimum()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleRating = 4.0;
            });

            var strong = new AudibleBookMetadata { AverageRating = 4.3, NumRatings = 10_000 };
            Assert.True(FilterEvaluator.CheckDeep(strong, profile).Passed);
        }

        [Fact]
        public void CheckDeep_FailsItem_WhenSampleSizeBelowMinimum()
        {
            // 5.0 average with 3 ratings is noise — MinAudibleNumRatings exists to reject it.
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleRating = 4.0;
                p.MinAudibleNumRatings = 50;
            });

            var thinlyReviewed = new AudibleBookMetadata { AverageRating = 5.0, NumRatings = 3 };
            var decision = FilterEvaluator.CheckDeep(thinlyReviewed, profile);
            Assert.False(decision.Passed);
            Assert.Contains("rating sample", decision.Reason!);
        }

        [Fact]
        public void CheckDeep_PassesItem_WhenSampleSizeMet_AndRatingHighEnough()
        {
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleRating = 4.0;
                p.MinAudibleNumRatings = 50;
            });

            var ok = new AudibleBookMetadata { AverageRating = 4.6, NumRatings = 120 };
            Assert.True(FilterEvaluator.CheckDeep(ok, profile).Passed);
        }

        [Fact]
        public void CheckDeep_SampleSizeAlone_FailsWhenBelow_ButNoRatingData()
        {
            // Rarer combo: operator only configured MinAudibleNumRatings (not MinAudibleRating).
            // The rating-data-missing check must still fire because operator opted into a
            // rating-bound decision.
            var profile = MakeProfile(p =>
            {
                p.DeepFilterEnabled = true;
                p.AllowAbridged = true;
                p.MinAudibleNumRatings = 100;
            });

            var none = new AudibleBookMetadata { AverageRating = null, NumRatings = null };
            Assert.False(FilterEvaluator.CheckDeep(none, profile).Passed);
        }

        [Fact]
        public void NeedsDeepMetadata_TrueWhenMinAudibleNumRatingsSet()
        {
            var profile = new FilterProfile
            {
                DeepFilterEnabled = true,
                AllowAbridged = true,
                MinAudibleNumRatings = 50
            };
            Assert.True(FilterEvaluator.NeedsDeepMetadata(profile));
        }

        // -------------------------------------------------------------------------
        // NeedsDeepMetadata
        // -------------------------------------------------------------------------

        [Fact]
        public void NeedsDeepMetadata_FalseWhenDeepDisabled()
        {
            var profile = new FilterProfile { DeepFilterEnabled = false, MinRuntimeHours = 5 };
            Assert.False(FilterEvaluator.NeedsDeepMetadata(profile));
        }

        [Fact]
        public void NeedsDeepMetadata_TrueWhenAbridgedImplicit()
        {
            // DeepFilterEnabled && !AllowAbridged — abridged rejection alone triggers the deep
            // lookup because we can't know an item's abridged-ness without metadata.
            var profile = new FilterProfile { DeepFilterEnabled = true, AllowAbridged = false };
            Assert.True(FilterEvaluator.NeedsDeepMetadata(profile));
        }

        [Fact]
        public void NeedsDeepMetadata_FalseWhenAllDeepFieldsDefault()
        {
            var profile = new FilterProfile { DeepFilterEnabled = true, AllowAbridged = true };
            Assert.False(FilterEvaluator.NeedsDeepMetadata(profile));
        }

        [Fact]
        public void NeedsDeepMetadata_TrueWhenAnyDeepFieldSet()
        {
            var profile = new FilterProfile
            {
                DeepFilterEnabled = true,
                AllowAbridged = true,
                MinRuntimeHours = 2
            };
            Assert.True(FilterEvaluator.NeedsDeepMetadata(profile));
        }
    }
}
