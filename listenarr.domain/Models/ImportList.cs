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
    /// A subscription to an external "list" of books (e.g. a Goodreads Listopia list). The
    /// <see cref="ImportListSyncService"/> walks every enabled ImportList on a schedule, fetches
    /// the current contents through the matching <c>IImportListProvider</c>, applies the
    /// configured <see cref="FilterProfile"/>, resolves each entry to an Audible ASIN, and adds
    /// new audiobooks to the library.
    /// </summary>
    /// <remarks>
    /// Mirrors the shape of Readarr's <c>ImportListDefinition</c> but adapted to Listenarr's
    /// flatter, per-entity storage model: provider-specific settings live in <see cref="SettingsJson"/>
    /// (a Dictionary&lt;string,object&gt; bag) and the provider does its own binding/validation.
    /// </remarks>
    public class ImportList
    {
        /// <summary>Primary key.</summary>
        [Key]
        public int Id { get; set; }

        /// <summary>User-facing label. Must be unique across all import lists.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Provider discriminator; matches <c>IImportListProvider.ProviderType</c>. For v1 the
        /// only supported value is <c>"goodreads-list"</c>.
        /// </summary>
        public string ProviderType { get; set; } = string.Empty;

        /// <summary>Whether this list participates in scheduled syncs.</summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// Monitored flag propagated to every audiobook added via this list. When false, imports
        /// are added as unmonitored (visible in the library but not searched for downloads).
        /// </summary>
        public bool ShouldMonitor { get; set; } = true;

        /// <summary>
        /// Optional quality profile to assign to imported audiobooks. Defaults to the system
        /// default profile (selected inside <c>LibraryAddService</c>) when null.
        /// </summary>
        public int? QualityProfileId { get; set; }

        /// <summary>
        /// Optional filter profile applied at sync time. When null, no filtering is performed
        /// (every item the provider returns is added if it resolves to an ASIN).
        /// </summary>
        public int? FilterProfileId { get; set; }

        /// <summary>
        /// Optional destination root folder. When null, <c>LibraryAddService</c> falls back to
        /// the first configured root folder.
        /// </summary>
        public string? RootFolderPath { get; set; }

        /// <summary>Hours between auto-syncs. Defaults to 24 to be polite to upstream sources.</summary>
        public int SyncIntervalHours { get; set; } = 24;

        /// <summary>
        /// Provider-specific settings, serialized as JSON. The shape is owned by the provider
        /// (see <see cref="IImportListProvider.SettingsSchema"/>). For Goodreads:
        /// <c>{ "ListId": 264, "BaseUrl": "www.goodreads.com" }</c>.
        /// </summary>
        public string SettingsJson { get; set; } = "{}";

        /// <summary>Creation timestamp (UTC).</summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>Last-updated timestamp (UTC). Touched by every <c>UpsertAsync</c>.</summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Timestamp of the most recent sync attempt (whether it succeeded or failed). Used to
        /// avoid hammering a misconfigured list when its <see cref="SyncIntervalHours"/> elapses.
        /// </summary>
        public DateTime? LastSyncedAt { get; set; }

        /// <summary>Timestamp of the most recent successful sync. Only updated when no error occurs.</summary>
        public DateTime? LastSuccessfulSyncAt { get; set; }

        /// <summary>Last non-null error message, truncated to 2048 characters. Cleared on success.</summary>
        public string? LastError { get; set; }

        /// <summary>
        /// Typed accessor over <see cref="SettingsJson"/>. Not mapped by EF; the provider layer
        /// round-trips values through this property when reading/writing provider settings.
        /// </summary>
        /// <remarks>
        /// Intentionally mirrors <c>DownloadClientConfiguration.Settings</c> — the serializer is
        /// tolerant of both PascalCase and camelCase keys because provider authors may write
        /// either style when assembling requests from the controller.
        /// </remarks>
        [NotMapped]
        public Dictionary<string, object> Settings
        {
            get => string.IsNullOrWhiteSpace(SettingsJson)
                ? new Dictionary<string, object>()
                : JsonSerializer.Deserialize<Dictionary<string, object>>(SettingsJson) ?? new Dictionary<string, object>();
            set => SettingsJson = JsonSerializer.Serialize(value ?? new Dictionary<string, object>());
        }
    }
}
