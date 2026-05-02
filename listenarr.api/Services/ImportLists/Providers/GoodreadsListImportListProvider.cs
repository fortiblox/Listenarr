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
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HtmlAgilityPack;

namespace Listenarr.Api.Services.ImportLists.Providers
{
    /// <summary>
    /// Unauthenticated Goodreads Listopia importer. Pulls a public list by numeric id.
    /// </summary>
    /// <remarks>
    /// Two fetch strategies are attempted in order:
    /// <list type="number">
    ///   <item>
    ///     The iOS-app XML endpoint <c>listopia.xml</c> — Readarr's approach. Goodreads killed
    ///     public developer API keys in December 2020, so the iOS app's hardcoded key is used
    ///     along with matching iPhone <c>User-Agent</c> + <c>x-gr-*</c> / <c>X_APPLE_*</c>
    ///     headers. Plain requests are rejected. See
    ///     <c>src/NzbDrone.Core/MetadataSource/Goodreads/GoodreadsProxy.cs:71-111</c>.
    ///   </item>
    ///   <item>
    ///     If the XML endpoint returns 403/404/empty, fall back to scraping the paginated HTML
    ///     list page <c>/list/show/{id}?page={n}</c>. Matches the validated Python bridge
    ///     (<c>goodreads_bridge/fetch.py</c>). HTML parsing uses HtmlAgilityPack.
    ///   </item>
    /// </list>
    /// Paging is capped at 100 pages per Readarr's safety rail; Goodreads loops once past 100.
    /// </remarks>
    public sealed class GoodreadsListImportListProvider : ImportListProviderBase<GoodreadsListSettings>
    {
        /// <summary>Reversed-at-runtime to match Readarr's obfuscation. The literal is the Goodreads iOS app key.</summary>
        private const string GoodreadsIosKey = "T7rSxXydAsZg0dU3PjzFhw";

        private const int MaxPages = 100;
        private const int ItemsPerPage = 30;

        private static readonly Regex BookIdPattern = new(
            @"/book/show/(\d+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<GoodreadsListImportListProvider> _logger;

        public GoodreadsListImportListProvider(
            IHttpClientFactory httpClientFactory,
            ILogger<GoodreadsListImportListProvider> logger)
        {
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <inheritdoc/>
        public override string ProviderType => "goodreads-list";

        /// <inheritdoc/>
        public override string DisplayName => "Goodreads List";

        /// <inheritdoc/>
        public override IReadOnlyList<ImportListSettingField> SettingsSchema { get; } = new[]
        {
            new ImportListSettingField
            {
                Name = "ListId",
                Label = "List ID",
                Type = "int",
                Required = true,
                HelpText = "Numeric Goodreads Listopia id. Visit https://www.goodreads.com/list/show/{id} and copy the number from the URL."
            },
            new ImportListSettingField
            {
                Name = "BaseUrl",
                Label = "Base URL",
                Type = "string",
                Required = false,
                DefaultValue = "www.goodreads.com",
                HelpText = "Override only if you are proxying Goodreads. Leave default for standard use."
            }
        };

        /// <inheritdoc/>
        public override async Task<ImportListTestResult> TestAsync(
            Dictionary<string, object> settings,
            CancellationToken ct = default)
        {
            var typed = BindSettings(settings);
            if (typed.ListId <= 0)
            {
                return ImportListTestResult.Failure("List ID must be a positive integer.");
            }

            try
            {
                var http = _httpClientFactory.CreateClient(HttpClientName);
                var xmlItems = await FetchIosPageAsync(http, typed, page: 1, ct).ConfigureAwait(false);
                if (xmlItems != null && xmlItems.Count > 0)
                {
                    return ImportListTestResult.Ok(
                        $"Reached Goodreads iOS endpoint; first page returned {xmlItems.Count} item(s).",
                        xmlItems.Count);
                }

                var htmlItems = await FetchHtmlPageAsync(http, typed, page: 1, ct).ConfigureAwait(false);
                if (htmlItems != null && htmlItems.Count > 0)
                {
                    return ImportListTestResult.Ok(
                        $"Reached Goodreads HTML page; first page returned {htmlItems.Count} item(s).",
                        htmlItems.Count);
                }

                return ImportListTestResult.Failure("Both iOS XML and HTML fetches returned zero items.");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Goodreads list test failed (HTTP error): list={ListId}", typed.ListId);
                return ImportListTestResult.Failure($"HTTP error contacting Goodreads: {ex.Message}");
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogWarning(ex, "Goodreads list test failed: list={ListId}", typed.ListId);
                return ImportListTestResult.Failure($"Unexpected error: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        protected override async IAsyncEnumerable<ImportListItem> FetchInternalAsync(
            Dictionary<string, object> settings,
            [EnumeratorCancellation] CancellationToken ct)
        {
            var typed = BindSettings(settings);
            if (typed.ListId <= 0)
            {
                _logger.LogWarning("Goodreads provider invoked without a valid ListId; yielding nothing");
                yield break;
            }

            var http = _httpClientFactory.CreateClient(HttpClientName);

            // First try the iOS XML endpoint. If page 1 fails, immediately fall back to HTML.
            var primaryOk = true;
            List<ImportListItem>? firstPage = null;
            try
            {
                firstPage = await FetchIosPageAsync(http, typed, page: 1, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Goodreads iOS endpoint unreachable; falling back to HTML scrape");
                primaryOk = false;
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Goodreads iOS endpoint returned unparseable XML; falling back to HTML scrape");
                primaryOk = false;
            }

            if (primaryOk && firstPage is { Count: > 0 })
            {
                foreach (var item in firstPage)
                {
                    yield return item;
                }

                for (var page = 2; page <= MaxPages; page++)
                {
                    ct.ThrowIfCancellationRequested();

                    List<ImportListItem>? next = null;
                    try
                    {
                        next = await FetchIosPageAsync(http, typed, page, ct).ConfigureAwait(false);
                    }
                    catch (HttpRequestException ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "Goodreads iOS fetch failed mid-stream at page {Page}; stopping pagination",
                            page);
                        break;
                    }

                    if (next == null || next.Count == 0)
                    {
                        break;
                    }

                    foreach (var item in next)
                    {
                        yield return item;
                    }
                }

                yield break;
            }

            // HTML fallback: dedupe across pages, stop when a page contributes nothing new.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var page = 1; page <= MaxPages; page++)
            {
                ct.ThrowIfCancellationRequested();

                List<ImportListItem>? htmlPage = null;
                try
                {
                    htmlPage = await FetchHtmlPageAsync(http, typed, page, ct).ConfigureAwait(false);
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning(ex, "Goodreads HTML fetch failed at page {Page}; stopping", page);
                    break;
                }

                if (htmlPage == null || htmlPage.Count == 0)
                {
                    break;
                }

                var added = 0;
                foreach (var item in htmlPage)
                {
                    var key = !string.IsNullOrWhiteSpace(item.BookGoodreadsId)
                        ? $"book:{item.BookGoodreadsId}"
                        : $"ta:{item.Title}|{item.Author}";
                    if (!seen.Add(key))
                    {
                        continue;
                    }

                    added++;
                    yield return item;
                }

                if (added == 0)
                {
                    // Pagination wrap — stop before the page-100 safety rail in the common case.
                    break;
                }
            }
        }

        // -----------------------------------------------------------------------------
        // iOS XML endpoint
        // -----------------------------------------------------------------------------

        private async Task<List<ImportListItem>?> FetchIosPageAsync(
            HttpClient http,
            GoodreadsListSettings settings,
            int page,
            CancellationToken ct)
        {
            var baseHost = string.IsNullOrWhiteSpace(settings.BaseUrl)
                ? "www.goodreads.com"
                : settings.BaseUrl;
            var url = string.Format(
                CultureInfo.InvariantCulture,
                "https://{0}/book/list/listopia.xml?id={1}&page={2}&format=xml&items_per_page={3}&key={4}&_nc=1",
                baseHost,
                settings.ListId,
                page,
                ItemsPerPage,
                GoodreadsIosKey);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            ApplyIosHeaders(request);

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
                .ConfigureAwait(false);

            // 403 / 404 -> caller should fall back to HTML. Return null (not throw) so the
            // pagination loop can distinguish this from transient failures.
            if (response.StatusCode == HttpStatusCode.Forbidden || response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogDebug(
                    "Goodreads iOS endpoint returned {Status} for list {ListId} page {Page}",
                    (int)response.StatusCode, settings.ListId, page);
                return null;
            }

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body))
            {
                return new List<ImportListItem>();
            }

            return ParseIosXml(body);
        }

        internal static List<ImportListItem> ParseIosXml(string xmlBody)
        {
            ArgumentException.ThrowIfNullOrEmpty(xmlBody);

            XDocument doc;
            try
            {
                doc = XDocument.Parse(xmlBody, LoadOptions.None);
            }
            catch (System.Xml.XmlException ex)
            {
                throw new InvalidOperationException(
                    "Goodreads returned a non-XML body on the iOS endpoint.",
                    ex);
            }

            var items = new List<ImportListItem>();
            // The iOS response nests <list><books><book/></books></list>.
            foreach (var book in doc.Descendants("book"))
            {
                var editionId = (string?)book.Element("id");
                var work = book.Element("work");
                var workId = (string?)work?.Element("id");
                var workTitle = (string?)work?.Element("original_title")
                                ?? (string?)book.Element("title");

                // Author: first <authors><author/></authors>
                var firstAuthor = book.Element("authors")?.Elements("author").FirstOrDefault();
                var authorName = ((string?)firstAuthor?.Element("name") ?? string.Empty).Trim();
                var authorId = (string?)firstAuthor?.Element("id");

                var title = (workTitle ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(title))
                {
                    continue;
                }

                items.Add(new ImportListItem
                {
                    Title = title,
                    Author = authorName,
                    Authors = string.IsNullOrWhiteSpace(authorName)
                        ? new List<string>()
                        : new List<string> { authorName },
                    WorkGoodreadsId = string.IsNullOrWhiteSpace(workId) ? null : workId,
                    BookGoodreadsId = string.IsNullOrWhiteSpace(editionId) ? null : editionId,
                    AuthorGoodreadsId = string.IsNullOrWhiteSpace(authorId) ? null : authorId
                });
            }

            return items;
        }

        // -----------------------------------------------------------------------------
        // HTML fallback
        // -----------------------------------------------------------------------------

        private async Task<List<ImportListItem>?> FetchHtmlPageAsync(
            HttpClient http,
            GoodreadsListSettings settings,
            int page,
            CancellationToken ct)
        {
            var baseHost = string.IsNullOrWhiteSpace(settings.BaseUrl)
                ? "www.goodreads.com"
                : settings.BaseUrl;
            var url = string.Format(
                CultureInfo.InvariantCulture,
                "https://{0}/list/show/{1}?page={2}",
                baseHost,
                settings.ListId,
                page);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            // Polite, non-impersonating UA for the HTML path (matches goodreads_bridge).
            request.Headers.TryAddWithoutValidation(
                "User-Agent",
                "Listenarr/ImportLists (+https://github.com/listenarr; polite poller)");
            request.Headers.TryAddWithoutValidation("Accept", "*/*");

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogDebug("Goodreads HTML endpoint 404 for list {ListId} page {Page}", settings.ListId, page);
                return null;
            }

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body))
            {
                return new List<ImportListItem>();
            }

            return ParseHtml(body);
        }

        internal static List<ImportListItem> ParseHtml(string htmlBody)
        {
            ArgumentException.ThrowIfNullOrEmpty(htmlBody);

            var doc = new HtmlDocument();
            doc.LoadHtml(htmlBody);

            var items = new List<ImportListItem>();

            // Goodreads list pages render as a table.tableList with rows carrying the itemtype
            // "http://schema.org/Book". Older layouts use bare "a.bookTitle" anchors; both are
            // supported here because the HTML has rotated between these shapes historically.
            var rows = doc.DocumentNode.SelectNodes("//tr[contains(@itemtype,'Book')]")
                       ?? doc.DocumentNode.SelectNodes("//table[contains(@class,'tableList')]//tr");

            if (rows != null)
            {
                foreach (var row in rows)
                {
                    var titleAnchor = row.SelectSingleNode(".//a[contains(@class,'bookTitle')]");
                    if (titleAnchor == null)
                    {
                        continue;
                    }

                    var authorAnchor = row.SelectSingleNode(".//a[contains(@class,'authorName')]");
                    var item = ParseAnchor(titleAnchor, authorAnchor);
                    if (item != null)
                    {
                        items.Add(item);
                    }
                }

                if (items.Count > 0)
                {
                    return items;
                }
            }

            // Fallback: older layout — just the title anchors; authors unknown.
            var bareAnchors = doc.DocumentNode.SelectNodes("//a[contains(@class,'bookTitle')]");
            if (bareAnchors != null)
            {
                foreach (var anchor in bareAnchors)
                {
                    var item = ParseAnchor(anchor, authorAnchor: null);
                    if (item != null)
                    {
                        items.Add(item);
                    }
                }
            }

            return items;
        }

        private static ImportListItem? ParseAnchor(HtmlNode titleAnchor, HtmlNode? authorAnchor)
        {
            var href = titleAnchor.GetAttributeValue("href", string.Empty);
            string? bookId = null;
            if (!string.IsNullOrEmpty(href))
            {
                var match = BookIdPattern.Match(href);
                if (match.Success)
                {
                    bookId = match.Groups[1].Value;
                }
            }

            // Prefer the nested <span itemprop="name"> when present — avoids pulling the
            // sibling "(series, #N)" suffix into the title.
            var nameNode = titleAnchor.SelectSingleNode(".//span[@itemprop='name']") ?? titleAnchor;
            var title = WebUtility.HtmlDecode(nameNode.InnerText?.Trim() ?? string.Empty);
            if (string.IsNullOrEmpty(title))
            {
                return null;
            }

            var author = string.Empty;
            if (authorAnchor != null)
            {
                var authorNameNode = authorAnchor.SelectSingleNode(".//span[@itemprop='name']") ?? authorAnchor;
                author = WebUtility.HtmlDecode(authorNameNode.InnerText?.Trim() ?? string.Empty);
            }

            return new ImportListItem
            {
                Title = title,
                Author = author,
                Authors = string.IsNullOrWhiteSpace(author) ? new List<string>() : new List<string> { author },
                BookGoodreadsId = bookId
            };
        }

        // -----------------------------------------------------------------------------
        // HTTP plumbing
        // -----------------------------------------------------------------------------

        /// <summary>
        /// Named HttpClient identifier — registered by
        /// <c>AppServiceRegistrationExtensions.AddListenarrAppServices</c>. Using a named client
        /// avoids the awkwardness of <c>AddHttpClient{TProvider}</c> when the provider is ALSO
        /// resolved via <c>IEnumerable{IImportListProvider}</c>.
        /// </summary>
        public const string HttpClientName = "goodreads-list";

        private static void ApplyIosHeaders(HttpRequestMessage request)
        {
            // Lifted verbatim from Readarr's GoodreadsProxy; Goodreads rejects non-iOS UAs.
            request.Headers.TryAddWithoutValidation("User-Agent", "Goodreads/3.33.1 (iPhone; iOS 14.3; Scale/3.00)");
            request.Headers.TryAddWithoutValidation("X_APPLE_DEVICE_MODEL", "iPhone");
            request.Headers.TryAddWithoutValidation("x-gr-os-version", "iOS 14.3");
            request.Headers.TryAddWithoutValidation("Accept-Language", "en-GB;q=1");
            request.Headers.TryAddWithoutValidation("X_APPLE_APP_VERSION", "761");
            request.Headers.TryAddWithoutValidation("x-gr-app-version", "761");
            request.Headers.TryAddWithoutValidation("x-gr-hw-model", "iPhone11,6");
            request.Headers.TryAddWithoutValidation("X_APPLE_SYSTEM_VERSION", "14.3");
            request.Headers.Connection.Add("keep-alive");
        }
    }
}
