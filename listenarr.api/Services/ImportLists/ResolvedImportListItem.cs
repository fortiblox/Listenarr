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
using Listenarr.Domain.Models;

namespace Listenarr.Api.Services.ImportLists
{
    /// <summary>
    /// An <see cref="ImportListItem"/> after ASIN resolution (post-resolve stage). Carries the
    /// original source item plus the ASIN (if any) and the best-match Audible search result the
    /// resolver found. The deep filter evaluator consumes the full <see cref="AudibleBookMetadata"/>
    /// separately after a second API call.
    /// </summary>
    public sealed class ResolvedImportListItem
    {
        /// <summary>The source item the resolver was given.</summary>
        public ImportListItem Source { get; set; } = new();

        /// <summary>Resolved Audible ASIN, or null if no confident match was found.</summary>
        public string? Asin { get; set; }

        /// <summary>
        /// Best-match Audible search result snapshot used during resolution. Exposed so the
        /// sync service can pass it straight to <c>LibraryAddService</c> without re-searching.
        /// </summary>
        public AudibleSearchResult? SearchResult { get; set; }
    }
}
