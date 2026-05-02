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
namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// Describes a single settings field for a provider. Used by the <c>GET /importlist/schema</c>
    /// endpoint so UI clients can render a form without hard-coding the field list.
    /// </summary>
    public sealed class ImportListSettingField
    {
        /// <summary>Dictionary key on <see cref="ImportList.Settings"/> — matches the setting's property name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Human-readable label.</summary>
        public string Label { get; set; } = string.Empty;

        /// <summary>Optional longer description shown next to the field in the UI.</summary>
        public string? HelpText { get; set; }

        /// <summary>Widget hint: <c>"string"</c>, <c>"int"</c>, <c>"bool"</c>, or <c>"select"</c>.</summary>
        public string Type { get; set; } = "string";

        /// <summary>Whether the field is required for a valid configuration.</summary>
        public bool Required { get; set; }

        /// <summary>
        /// When true, the field carries a credential or token. The server masks the value on
        /// read responses and, on update, treats a blank submitted value as "keep the stored
        /// value" — mirroring how <c>DownloadClient</c>/<c>Indexer</c> controllers handle
        /// password fields.
        /// </summary>
        public bool IsSecret { get; set; }

        /// <summary>Optional default value offered to the UI on create.</summary>
        public object? DefaultValue { get; set; }
    }
}
