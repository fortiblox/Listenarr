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

namespace Listenarr.Domain.Models
{
    /// <summary>
    /// One audit-trail row per sync run. Rows are written once at the start of a run (with
    /// <see cref="CompletedAt"/> null) and updated in-place at the end with the final counts and
    /// any error message, so an interrupted sync still leaves a useful record.
    /// </summary>
    public class ImportListSyncLog
    {
        /// <summary>Primary key.</summary>
        [Key]
        public int Id { get; set; }

        /// <summary>FK to <see cref="ImportList.Id"/>. Cascade-deletes with the parent list.</summary>
        public int ImportListId { get; set; }

        /// <summary>When the sync started (UTC).</summary>
        public DateTime StartedAt { get; set; } = DateTime.UtcNow;

        /// <summary>When the sync finished (UTC). Null while the sync is still running.</summary>
        public DateTime? CompletedAt { get; set; }

        /// <summary>Total items returned by the provider (pre-filter).</summary>
        public int Fetched { get; set; }

        /// <summary>Items successfully added to the library.</summary>
        public int Added { get; set; }

        /// <summary>Items skipped because a matching audiobook already exists.</summary>
        public int Exists { get; set; }

        /// <summary>Items dropped by the filter profile at any stage.</summary>
        public int Filtered { get; set; }

        /// <summary>
        /// Items that could not be resolved to an Audible ASIN. Distinguished from
        /// <see cref="Filtered"/> so operators can tell "my filter is too strict" from
        /// "my list has books Audible doesn't carry".
        /// </summary>
        public int Missed { get; set; }

        /// <summary>Items that failed to add due to an error in LibraryAddService.</summary>
        public int Failed { get; set; }

        /// <summary>Overall success flag. False means a fetch or transient error aborted the run.</summary>
        public bool Succeeded { get; set; }

        /// <summary>Error message if <see cref="Succeeded"/> is false. Truncated to 2048 characters.</summary>
        public string? ErrorMessage { get; set; }
    }
}
