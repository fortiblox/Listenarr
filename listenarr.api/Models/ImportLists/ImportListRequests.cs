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

namespace Listenarr.Api.Models.ImportLists
{
    /// <summary>
    /// Create payload for <c>POST /api/v1/importlist</c>. Provider-specific settings land in
    /// <see cref="Settings"/> as a loose dictionary.
    /// </summary>
    public sealed class CreateImportListRequest
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(256, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Required(AllowEmptyStrings = false)]
        [StringLength(64, MinimumLength = 1)]
        public string ProviderType { get; set; } = string.Empty;

        public bool IsEnabled { get; set; } = true;
        public bool ShouldMonitor { get; set; } = true;
        public int? QualityProfileId { get; set; }
        public int? FilterProfileId { get; set; }

        [StringLength(1024)]
        public string? RootFolderPath { get; set; }

        /// <summary>Sweep cadence in hours. Minimum 1 — anything tighter hammers list providers.</summary>
        [Range(1, 8760)]
        public int SyncIntervalHours { get; set; } = 24;

        public Dictionary<string, object> Settings { get; set; } = new();
    }

    /// <summary>
    /// Update payload for <c>PUT /api/v1/importlist/{id}</c>. Same shape as
    /// <see cref="CreateImportListRequest"/>; secret-typed settings fields (per provider schema)
    /// preserve the stored value when submitted as an empty string, mirroring the UI-masking
    /// convention used by DownloadClient/Indexer controllers.
    /// </summary>
    public sealed class UpdateImportListRequest
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(256, MinimumLength = 1)]
        public string Name { get; set; } = string.Empty;

        [Required(AllowEmptyStrings = false)]
        [StringLength(64, MinimumLength = 1)]
        public string ProviderType { get; set; } = string.Empty;

        public bool IsEnabled { get; set; } = true;
        public bool ShouldMonitor { get; set; } = true;
        public int? QualityProfileId { get; set; }
        public int? FilterProfileId { get; set; }

        [StringLength(1024)]
        public string? RootFolderPath { get; set; }

        [Range(1, 8760)]
        public int SyncIntervalHours { get; set; } = 24;

        public Dictionary<string, object> Settings { get; set; } = new();
    }
}
