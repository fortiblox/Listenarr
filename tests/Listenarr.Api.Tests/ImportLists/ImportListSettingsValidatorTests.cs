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
using System.Text.Json;
using Listenarr.Api.Services.ImportLists;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    /// <summary>
    /// Unit tests for <see cref="ImportListSettingsValidator"/> — the save-time gate that stops
    /// unknown or missing settings from reaching persistence. Covers the "no silent drop" rule:
    /// a typo in the UI must surface as a 400, not vanish into a dictionary.
    /// </summary>
    public class ImportListSettingsValidatorTests
    {
        private static readonly IReadOnlyList<ImportListSettingField> Schema = new[]
        {
            new ImportListSettingField { Name = "ListId", Label = "List ID", Type = "int", Required = true },
            new ImportListSettingField { Name = "BaseUrl", Label = "Base URL", Type = "string", Required = false },
            new ImportListSettingField { Name = "ApiKey", Label = "API Key", Type = "string", Required = true, IsSecret = true },
        };

        [Fact]
        public void Validate_ReturnsEmpty_ForValidPayload()
        {
            var settings = new Dictionary<string, object>
            {
                ["ListId"] = 12345,
                ["BaseUrl"] = "www.goodreads.com",
                ["ApiKey"] = "super-secret"
            };

            var errors = ImportListSettingsValidator.Validate(settings, Schema);

            Assert.Empty(errors);
        }

        [Fact]
        public void Validate_RejectsUnknownKeys()
        {
            var settings = new Dictionary<string, object>
            {
                ["ListId"] = 12345,
                ["ApiKey"] = "k",
                ["unknownField"] = "oops"
            };

            var errors = ImportListSettingsValidator.Validate(settings, Schema);

            Assert.True(errors.ContainsKey("unknownField"));
            Assert.Contains("Unknown setting", errors["unknownField"][0]);
        }

        [Fact]
        public void Validate_FlagsMissingRequiredField()
        {
            var settings = new Dictionary<string, object>
            {
                ["BaseUrl"] = "www.goodreads.com"
            };

            var errors = ImportListSettingsValidator.Validate(settings, Schema);

            Assert.True(errors.ContainsKey("ListId"));
            Assert.True(errors.ContainsKey("ApiKey"));
        }

        [Fact]
        public void Validate_TreatsEmptyStringAsMissing_ForRequiredField()
        {
            var settings = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "   "
            };

            var errors = ImportListSettingsValidator.Validate(settings, Schema);

            Assert.True(errors.ContainsKey("ApiKey"));
        }

        [Fact]
        public void Validate_TreatsJsonNullAsMissing_ForRequiredField()
        {
            // The UI sends settings via JSON; after round-trip, values land as JsonElement rather
            // than raw types. The validator must see JsonValueKind.Null as "missing".
            var jsonDoc = JsonDocument.Parse("{ \"ListId\": 1, \"ApiKey\": null }");
            var settings = new Dictionary<string, object>();
            foreach (var prop in jsonDoc.RootElement.EnumerateObject())
            {
                settings[prop.Name] = prop.Value;
            }

            var errors = ImportListSettingsValidator.Validate(settings, Schema);

            Assert.True(errors.ContainsKey("ApiKey"));
        }

        [Fact]
        public void Validate_AcceptsNullSettings_ReportingOnlyMissingRequired()
        {
            var errors = ImportListSettingsValidator.Validate(null, Schema);

            Assert.True(errors.ContainsKey("ListId"));
            Assert.True(errors.ContainsKey("ApiKey"));
            Assert.False(errors.ContainsKey("BaseUrl"));
        }

        [Fact]
        public void Validate_ThrowsOnNullSchema()
        {
            Assert.Throws<ArgumentNullException>(() =>
                ImportListSettingsValidator.Validate(new Dictionary<string, object>(), null!));
        }
    }
}
