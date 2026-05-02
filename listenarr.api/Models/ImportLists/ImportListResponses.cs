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

namespace Listenarr.Api.Models.ImportLists
{
    /// <summary>Response DTO returned by all read endpoints on <c>ImportListsController</c>.</summary>
    public sealed class ImportListResponse
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ProviderType { get; set; } = string.Empty;
        public string? ProviderDisplayName { get; set; }
        public bool IsEnabled { get; set; }
        public bool ShouldMonitor { get; set; }
        public int? QualityProfileId { get; set; }
        public string? QualityProfileName { get; set; }
        public int? FilterProfileId { get; set; }
        public string? FilterProfileName { get; set; }
        public string? RootFolderPath { get; set; }
        public int SyncIntervalHours { get; set; }
        public Dictionary<string, object> Settings { get; set; } = new();
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public DateTime? LastSyncedAt { get; set; }
        public DateTime? LastSuccessfulSyncAt { get; set; }
        public string? LastError { get; set; }
    }

    /// <summary>Thin wrapper over <see cref="ImportListTestResult"/> for the <c>/test</c> endpoints.</summary>
    public sealed class ImportListTestResponse
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int SampleItemCount { get; set; }
    }

    /// <summary>Sync-log projection returned by <c>GET /api/v1/importlist/{id}/logs</c>.</summary>
    public sealed class ImportListSyncLogResponse
    {
        public int Id { get; set; }
        public int ImportListId { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public int Fetched { get; set; }
        public int Added { get; set; }
        public int Exists { get; set; }
        public int Filtered { get; set; }
        public int Missed { get; set; }
        public int Failed { get; set; }
        public bool Succeeded { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>One entry in the schema endpoint; describes a provider + its settings shape.</summary>
    public sealed class ImportListSchemaResponse
    {
        public string ProviderType { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public IReadOnlyList<ImportListSettingField> SettingsFields { get; set; } = Array.Empty<ImportListSettingField>();
    }
}
