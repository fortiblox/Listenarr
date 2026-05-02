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
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Convenience base class: binds the loose <see cref="Dictionary{String,Object}"/> settings
    /// bag to a strongly-typed <typeparamref name="TSettings"/> via System.Text.Json. This mirrors
    /// how Listenarr's download-client adapters parse their per-instance settings without
    /// introducing a polymorphic-JSON pipeline at the EF layer.
    /// </summary>
    /// <typeparam name="TSettings">Provider-specific settings class; must have a public parameterless constructor.</typeparam>
    public abstract class ImportListProviderBase<TSettings> : IImportListProvider
        where TSettings : class, new()
    {
        /// <summary>Case-insensitive so callers can send either PascalCase or camelCase keys.</summary>
        private static readonly JsonSerializerOptions BindOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        /// <inheritdoc/>
        public abstract string ProviderType { get; }

        /// <inheritdoc/>
        public abstract string DisplayName { get; }

        /// <inheritdoc/>
        public abstract IReadOnlyList<ImportListSettingField> SettingsSchema { get; }

        /// <inheritdoc/>
        public abstract Task<ImportListTestResult> TestAsync(
            Dictionary<string, object> settings,
            CancellationToken ct = default);

        /// <summary>
        /// Concrete providers override <see cref="FetchInternalAsync"/>. The interface-level
        /// <see cref="FetchAsync"/> is sealed here to give us a uniform place to apply
        /// cross-cutting concerns (argument checks, cancellation-token propagation) later without
        /// editing each provider.
        /// </summary>
        public async IAsyncEnumerable<ImportListItem> FetchAsync(
            Dictionary<string, object> settings,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(settings);

            await foreach (var item in FetchInternalAsync(settings, ct).WithCancellation(ct))
            {
                if (item == null)
                {
                    continue;
                }

                yield return item;
            }
        }

        /// <summary>Provider-specific fetch implementation — override this, not <see cref="FetchAsync"/>.</summary>
        protected abstract IAsyncEnumerable<ImportListItem> FetchInternalAsync(
            Dictionary<string, object> settings,
            CancellationToken ct);

        /// <summary>
        /// Deserialize the loose settings bag into the typed settings class. Lenient about
        /// missing keys (defaults) but strict about parse errors: corrupt persisted JSON is a
        /// data-integrity problem that must surface, not be silently swallowed into defaults.
        /// Unknown keys are rejected at save-time by <see cref="ImportListSettingsValidator.Validate"/>
        /// so callers here can trust what comes out of the DB.
        /// </summary>
        protected static TSettings BindSettings(Dictionary<string, object> settings)
        {
            if (settings == null || settings.Count == 0)
            {
                return new TSettings();
            }

            try
            {
                var json = JsonSerializer.Serialize(settings, BindOptions);
                return JsonSerializer.Deserialize<TSettings>(json, BindOptions) ?? new TSettings();
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(
                    "Import list settings are malformed and could not be bound to the provider's settings type. " +
                    "Re-save the import list with valid values.",
                    ex);
            }
        }

    }
}
