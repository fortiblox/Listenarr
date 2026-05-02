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
using Listenarr.Api.Controllers;
using Listenarr.Api.Services.ImportLists;
using Moq;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    /// <summary>
    /// Coverage for the two internal helpers on <see cref="ImportListsController"/> that
    /// implement the secret-field contract:
    /// <see cref="ImportListsController.MaskSecrets"/> (read side) and
    /// <see cref="ImportListsController.MergeSettingsPreservingSecrets"/> (write side).
    /// The round-trip has to behave correctly: GET masks, PUT with blank preserves, PUT with a
    /// new value overwrites. These tests pin all three.
    /// </summary>
    public class ImportListsControllerSecretHandlingTests
    {
        private static readonly IReadOnlyList<ImportListSettingField> SchemaWithSecret = new[]
        {
            new ImportListSettingField { Name = "ListId", Type = "int", Required = true },
            new ImportListSettingField { Name = "ApiKey", Type = "string", Required = true, IsSecret = true }
        };

        [Fact]
        public void MaskSecrets_ReplacesSecretValues_WithEmptyStringSentinel()
        {
            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "real-secret-123"
            };

            var masked = ImportListsController.MaskSecrets(stored, SchemaWithSecret);

            Assert.Equal(1, Convert.ToInt32(masked["ListId"]));
            Assert.Equal(ImportListsController.MaskedSecretSentinel, masked["ApiKey"]);
        }

        [Fact]
        public void MaskSecrets_IsNonMutating()
        {
            var stored = new Dictionary<string, object>
            {
                ["ApiKey"] = "real-secret-123"
            };

            _ = ImportListsController.MaskSecrets(stored, SchemaWithSecret);

            Assert.Equal("real-secret-123", stored["ApiKey"]);
        }

        [Fact]
        public void MaskSecrets_LeavesSettingsUntouched_WhenSchemaHasNoSecrets()
        {
            var schema = new[]
            {
                new ImportListSettingField { Name = "ListId", Type = "int", Required = true }
            };
            var stored = new Dictionary<string, object> { ["ListId"] = 99 };

            var masked = ImportListsController.MaskSecrets(stored, schema);

            Assert.Equal(99, Convert.ToInt32(masked["ListId"]));
        }

        [Fact]
        public void MergeSettingsPreservingSecrets_KeepsStored_WhenSubmittedSecretIsBlank()
        {
            // UI rendered a masked field and sent it back as empty — must not clear the stored key.
            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "real-secret"
            };
            var submitted = new Dictionary<string, object>
            {
                ["ListId"] = 2,
                ["ApiKey"] = ""
            };
            var provider = ProviderWithSchema(SchemaWithSecret);

            var merged = ImportListsController.MergeSettingsPreservingSecrets(stored, submitted, provider);

            Assert.Equal(2, Convert.ToInt32(merged["ListId"]));
            Assert.Equal("real-secret", merged["ApiKey"]);
        }

        [Fact]
        public void MergeSettingsPreservingSecrets_OverwritesStored_WhenSubmittedSecretHasNewValue()
        {
            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "old-secret"
            };
            var submitted = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "new-secret"
            };

            var merged = ImportListsController.MergeSettingsPreservingSecrets(
                stored, submitted, ProviderWithSchema(SchemaWithSecret));

            Assert.Equal("new-secret", merged["ApiKey"]);
        }

        [Fact]
        public void MergeSettingsPreservingSecrets_PreservesUnsubmittedKeys()
        {
            // Older UI that doesn't know about newer keys must not silently clear them.
            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "old-secret",
                ["BaseUrl"] = "www.goodreads.com"
            };
            var submitted = new Dictionary<string, object>
            {
                ["ListId"] = 2
            };

            var merged = ImportListsController.MergeSettingsPreservingSecrets(
                stored, submitted, ProviderWithSchema(SchemaWithSecret));

            Assert.Equal(2, Convert.ToInt32(merged["ListId"]));
            Assert.Equal("old-secret", merged["ApiKey"]);
            Assert.Equal("www.goodreads.com", merged["BaseUrl"]);
        }

        [Fact]
        public void MergeSettingsPreservingSecrets_BlankNonSecret_OverwritesStored()
        {
            // Blank is meaningful for non-secret fields (user clearing a value). Only secrets
            // opt-in to the preserve-on-blank behaviour.
            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["BaseUrl"] = "www.goodreads.com"
            };
            var submitted = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["BaseUrl"] = ""
            };
            var provider = ProviderWithSchema(new[]
            {
                new ImportListSettingField { Name = "ListId", Type = "int", Required = true },
                new ImportListSettingField { Name = "BaseUrl", Type = "string", Required = false }
            });

            var merged = ImportListsController.MergeSettingsPreservingSecrets(stored, submitted, provider);

            Assert.Equal(string.Empty, merged["BaseUrl"]);
        }

        [Fact]
        public void MergeSettingsPreservingSecrets_HandlesJsonElementBlankSecret()
        {
            // Round-trip through System.Text.Json yields JsonElement values, not raw strings.
            var submittedJson = JsonDocument.Parse("{ \"ListId\": 1, \"ApiKey\": \"\" }");
            var submitted = new Dictionary<string, object>();
            foreach (var prop in submittedJson.RootElement.EnumerateObject())
            {
                submitted[prop.Name] = prop.Value;
            }

            var stored = new Dictionary<string, object>
            {
                ["ListId"] = 1,
                ["ApiKey"] = "real-secret"
            };

            var merged = ImportListsController.MergeSettingsPreservingSecrets(
                stored, submitted, ProviderWithSchema(SchemaWithSecret));

            Assert.Equal("real-secret", merged["ApiKey"]);
        }

        private static IImportListProvider ProviderWithSchema(IReadOnlyList<ImportListSettingField> schema)
        {
            var mock = new Mock<IImportListProvider>(MockBehavior.Strict);
            mock.SetupGet(p => p.SettingsSchema).Returns(schema);
            return mock.Object;
        }
    }
}
