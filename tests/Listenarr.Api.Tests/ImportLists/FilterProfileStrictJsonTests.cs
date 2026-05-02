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
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    /// <summary>
    /// Verifies that a corrupt JSON list column never silently coerces to an empty list. An
    /// empty fallback would widen the filter (e.g. make AllowedLanguages match anything), and
    /// the whole AAAA rule is "no silent widening of a user-authored filter."
    /// </summary>
    public class FilterProfileStrictJsonTests
    {
        [Fact]
        public void AllowedLanguages_ThrowsOnCorruptJson()
        {
            var profile = new FilterProfile
            {
                Name = "broken",
                AllowedLanguagesJson = "[\"eng\""   // missing closing bracket
            };

            var ex = Assert.Throws<InvalidOperationException>(() => _ = profile.AllowedLanguages);
            Assert.Contains("malformed JSON list", ex.Message);
        }

        [Fact]
        public void EmptyJson_YieldsEmptyList_NoThrow()
        {
            var profile = new FilterProfile
            {
                Name = "ok",
                AllowedLanguagesJson = "[]"
            };

            Assert.Empty(profile.AllowedLanguages);
        }

        [Fact]
        public void NullOrWhitespaceJson_YieldsEmptyList_NoThrow()
        {
            // Defaults from the migration are "[]", but a legacy NULL column should not blow up.
            var profile = new FilterProfile
            {
                Name = "legacy",
                AllowedLanguagesJson = string.Empty
            };

            Assert.Empty(profile.AllowedLanguages);
        }

        [Fact]
        public void RoundTrip_PreservesValues()
        {
            var profile = new FilterProfile
            {
                Name = "rt",
                AllowedLanguages = new List<string> { "eng", "spa" }
            };

            var profileFromDb = new FilterProfile
            {
                Name = "rt",
                AllowedLanguagesJson = profile.AllowedLanguagesJson
            };

            Assert.Equal(new[] { "eng", "spa" }, profileFromDb.AllowedLanguages);
        }
    }
}
