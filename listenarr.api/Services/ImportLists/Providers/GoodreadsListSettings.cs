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
namespace Listenarr.Api.Services.ImportLists.Providers
{
    /// <summary>Typed settings for <see cref="GoodreadsListImportListProvider"/>.</summary>
    public sealed class GoodreadsListSettings
    {
        /// <summary>
        /// Numeric Goodreads Listopia list id (the number in <c>/list/show/{id}</c> URLs).
        /// <c>0</c> indicates the user has not configured the provider yet.
        /// </summary>
        public int ListId { get; set; }

        /// <summary>
        /// Base host used for URL construction. Exposed for testing against fakes/mirrors;
        /// operators should leave this at the default unless they're running a proxy.
        /// </summary>
        public string BaseUrl { get; set; } = "www.goodreads.com";
    }
}
