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

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Save-time validator for a provider's settings bag. Keeps the validation rules in one
    /// place so both <see cref="ImportListProviderBase{T}"/> and controllers can use the same
    /// logic without either needing to know the other's generic closure.
    /// </summary>
    public static class ImportListSettingsValidator
    {
        /// <summary>
        /// Validates a settings payload against a provider schema. Rejects unknown keys (so a
        /// typo can't silently persist, and so a rollback to an older provider version can't
        /// quietly drop data), flags missing required fields, and returns a per-field error
        /// map suitable for <c>ValidationProblemDetails</c>.
        /// </summary>
        /// <returns>
        /// Empty dictionary when the payload is valid; otherwise a map of field-name → error
        /// messages.
        /// </returns>
        public static IReadOnlyDictionary<string, string[]> Validate(
            IReadOnlyDictionary<string, object>? settings,
            IReadOnlyList<ImportListSettingField> schema)
        {
            ArgumentNullException.ThrowIfNull(schema);
            settings ??= new Dictionary<string, object>(0);

            var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            var known = new HashSet<string>(schema.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var key in settings.Keys)
            {
                if (!known.Contains(key))
                {
                    Add(errors, key, $"Unknown setting '{key}' for this provider.");
                }
            }

            foreach (var field in schema)
            {
                if (!field.Required)
                {
                    continue;
                }

                if (!settings.TryGetValue(field.Name, out var value) || IsEmpty(value))
                {
                    Add(errors, field.Name, $"'{field.Label}' is required.");
                }
            }

            return errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
        }

        private static void Add(Dictionary<string, List<string>> bag, string key, string message)
        {
            if (!bag.TryGetValue(key, out var list))
            {
                list = new List<string>();
                bag[key] = list;
            }

            list.Add(message);
        }

        private static bool IsEmpty(object? value)
        {
            return value switch
            {
                null => true,
                string s => string.IsNullOrWhiteSpace(s),
                JsonElement je when je.ValueKind == JsonValueKind.Null => true,
                JsonElement je when je.ValueKind == JsonValueKind.String
                    => string.IsNullOrWhiteSpace(je.GetString()),
                _ => false
            };
        }
    }
}
