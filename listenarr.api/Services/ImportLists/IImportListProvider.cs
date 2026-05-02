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
    /// Pluggable import-list source. Implementations are registered as scoped
    /// <c>IImportListProvider</c> in DI; the sync service resolves an instance by
    /// <see cref="ProviderType"/> when processing a saved <see cref="ImportList"/>.
    /// </summary>
    public interface IImportListProvider
    {
        /// <summary>
        /// Stable discriminator persisted on <see cref="ImportList.ProviderType"/>. Must be
        /// globally unique across all registered providers (e.g. <c>"goodreads-list"</c>).
        /// </summary>
        string ProviderType { get; }

        /// <summary>Human-readable name for the schema endpoint + UI.</summary>
        string DisplayName { get; }

        /// <summary>Ordered field definitions surfaced by <c>GET /importlist/schema</c>.</summary>
        IReadOnlyList<ImportListSettingField> SettingsSchema { get; }

        /// <summary>
        /// Probe the upstream using the supplied settings bag. MUST NOT persist anything. A
        /// provider should return <see cref="ImportListTestResult.Success"/> = false with a
        /// descriptive message rather than throw for expected failures (404, 403, timeouts).
        /// </summary>
        Task<ImportListTestResult> TestAsync(
            Dictionary<string, object> settings,
            CancellationToken ct = default);

        /// <summary>
        /// Stream items from the upstream. Implementations should yield as soon as each page is
        /// parsed to keep memory bounded on large lists (Readarr caps Goodreads lists at 100
        /// pages × 30 items = 3000 entries).
        /// </summary>
        IAsyncEnumerable<ImportListItem> FetchAsync(
            Dictionary<string, object> settings,
            CancellationToken ct = default);
    }
}
