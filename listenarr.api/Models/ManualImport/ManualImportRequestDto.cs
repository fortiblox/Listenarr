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
using System.Text.Json.Serialization;
using static Listenarr.Api.Services.FileMover;

public class ManualImportRequestDto
{
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "interactive";

    [JsonPropertyName("action")]
    public FileAction Action { get; set; }

    [JsonPropertyName("includeCompanionFiles")]
    public bool IncludeCompanionFiles { get; set; }

    [JsonPropertyName("cleanupEmptySourceFolders")]
    public bool CleanupEmptySourceFolders { get; set; }

    /// <summary>
    /// When true, discard any existing audiobook.BasePath before resolving the
    /// destination so the file is re-placed strictly via the naming-pattern
    /// cascade. Intended for re-home operations after a misconfigured pattern
    /// or a prior bulk import has left audiobooks in the wrong on-disk layout.
    /// Default false preserves the existing "keep the user's custom folder"
    /// behaviour for standard manual imports.
    /// </summary>
    [JsonPropertyName("rebuildBasePath")]
    public bool RebuildBasePath { get; set; }

    [JsonPropertyName("items")]
    public List<ManualImportItemDto>? Items { get; set; }
}