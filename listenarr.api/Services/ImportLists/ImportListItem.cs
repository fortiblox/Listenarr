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
    /// The minimum information an <see cref="IImportListProvider"/> returns per entry. The sync
    /// service enriches this with an ASIN (via Audible search) and full Audible metadata before
    /// handing the item to <see cref="ILibraryAddService"/>.
    /// </summary>
    public sealed class ImportListItem
    {
        /// <summary>Audiobook title (required).</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>
        /// Primary author name (human-readable). Additional authors live in <see cref="Authors"/>.
        /// </summary>
        public string Author { get; set; } = string.Empty;

        /// <summary>
        /// All authors if the provider exposes more than one. Never null — always contains at
        /// least the primary author.
        /// </summary>
        public List<string> Authors { get; set; } = new();

        /// <summary>Goodreads work id (author-agnostic) when known — optional.</summary>
        public string? WorkGoodreadsId { get; set; }

        /// <summary>Goodreads book/edition id when known — optional.</summary>
        public string? BookGoodreadsId { get; set; }

        /// <summary>Goodreads author id when known — optional.</summary>
        public string? AuthorGoodreadsId { get; set; }

        /// <summary>ISBN when the provider publishes one — optional.</summary>
        public string? Isbn { get; set; }

        /// <summary>Audible ASIN when the provider publishes one — optional. Most providers leave this null.</summary>
        public string? Asin { get; set; }

        /// <summary>Optional cover image URL. Not load-bearing; lookup service backfills as needed.</summary>
        public string? ImageUrl { get; set; }
    }
}
