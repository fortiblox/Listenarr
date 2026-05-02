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
using System.Net;
using System.Net.Http;
using Listenarr.Api.Services.ImportLists;
using Listenarr.Api.Services.ImportLists.Providers;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using Xunit;

namespace Listenarr.Api.Tests.ImportLists
{
    public class GoodreadsListImportListProviderTests
    {
        private const string IosXmlSample = """
            <?xml version="1.0" encoding="UTF-8"?>
            <list>
              <page>1</page>
              <per_page>30</per_page>
              <total_books>2</total_books>
              <books>
                <book>
                  <id>12345</id>
                  <title>Example Book: The Audiobook Edition</title>
                  <work>
                    <id>67890</id>
                    <original_title>Example Book</original_title>
                  </work>
                  <authors>
                    <author>
                      <id>101</id>
                      <name>Alice Writer</name>
                    </author>
                  </authors>
                </book>
                <book>
                  <id>54321</id>
                  <title>Second Book</title>
                  <work>
                    <id>98765</id>
                    <original_title>Second Book</original_title>
                  </work>
                  <authors>
                    <author>
                      <id>202</id>
                      <name>Bob Writer</name>
                    </author>
                  </authors>
                </book>
              </books>
            </list>
            """;

        private const string HtmlSample = """
            <html><body>
            <table class="tableList">
              <tr itemtype="http://schema.org/Book">
                <td>
                  <a class="bookTitle" href="/book/show/1.Sample"><span itemprop="name">Sample Book Title</span></a>
                  <a class="authorName" href="/author/show/10"><span itemprop="name">Sample Author</span></a>
                </td>
              </tr>
              <tr itemtype="http://schema.org/Book">
                <td>
                  <a class="bookTitle" href="/book/show/2.Another"><span itemprop="name">Another Title</span></a>
                  <a class="authorName" href="/author/show/11"><span itemprop="name">Someone Else</span></a>
                </td>
              </tr>
            </table>
            </body></html>
            """;

        [Fact]
        public void ParseIosXml_ReturnsExpectedItems()
        {
            var items = GoodreadsListImportListProvider.ParseIosXml(IosXmlSample);

            Assert.Equal(2, items.Count);
            Assert.Equal("Example Book", items[0].Title);
            Assert.Equal("Alice Writer", items[0].Author);
            Assert.Equal("67890", items[0].WorkGoodreadsId);
            Assert.Equal("12345", items[0].BookGoodreadsId);
            Assert.Equal("101", items[0].AuthorGoodreadsId);
            Assert.Equal("Second Book", items[1].Title);
            Assert.Equal("Bob Writer", items[1].Author);
        }

        [Fact]
        public void ParseHtml_ReturnsExpectedItems()
        {
            var items = GoodreadsListImportListProvider.ParseHtml(HtmlSample);

            Assert.Equal(2, items.Count);
            Assert.Equal("Sample Book Title", items[0].Title);
            Assert.Equal("Sample Author", items[0].Author);
            Assert.Equal("1", items[0].BookGoodreadsId);
            Assert.Equal("Another Title", items[1].Title);
        }

        [Fact]
        public async Task FetchAsync_ReturnsParsedItems_ForValidIosResponse()
        {
            var factory = CreateHttpClientFactory(req =>
            {
                Assert.Contains("listopia.xml", req.RequestUri!.ToString());
                Assert.True(req.Headers.UserAgent.ToString().Contains("iPhone"));
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(IosXmlSample)
                };
            });

            var provider = new GoodreadsListImportListProvider(factory, Mock.Of<ILogger<GoodreadsListImportListProvider>>());
            var items = new List<ImportListItem>();
            var settings = new Dictionary<string, object> { ["ListId"] = 42 };
            await foreach (var item in provider.FetchAsync(settings))
            {
                items.Add(item);
                if (items.Count >= 4)
                {
                    break;
                }
            }

            Assert.NotEmpty(items);
            Assert.Contains(items, i => i.Title == "Example Book");
        }

        [Fact]
        public async Task FetchAsync_FallsBackToHtml_WhenIosReturns403()
        {
            var callCount = 0;
            var factory = CreateHttpClientFactory(req =>
            {
                callCount++;
                if (req.RequestUri!.ToString().Contains("listopia.xml"))
                {
                    return new HttpResponseMessage(HttpStatusCode.Forbidden);
                }

                Assert.Contains("/list/show/42", req.RequestUri.ToString());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(HtmlSample)
                };
            });

            var provider = new GoodreadsListImportListProvider(factory, Mock.Of<ILogger<GoodreadsListImportListProvider>>());
            var items = new List<ImportListItem>();
            var settings = new Dictionary<string, object> { ["ListId"] = 42 };
            await foreach (var item in provider.FetchAsync(settings))
            {
                items.Add(item);
                if (items.Count >= 4)
                {
                    break;
                }
            }

            Assert.Equal(2, items.Count);
            Assert.Contains(items, i => i.Title == "Sample Book Title");
            Assert.True(callCount >= 2);
        }

        [Fact]
        public async Task TestAsync_ReturnsFailure_WhenListIdMissing()
        {
            var factory = CreateHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK));
            var provider = new GoodreadsListImportListProvider(factory, Mock.Of<ILogger<GoodreadsListImportListProvider>>());
            var result = await provider.TestAsync(new Dictionary<string, object>());
            Assert.False(result.Success);
            Assert.Contains("positive", result.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task TestAsync_ReturnsSuccess_OnIosResponse()
        {
            var factory = CreateHttpClientFactory(req => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(IosXmlSample)
            });
            var provider = new GoodreadsListImportListProvider(factory, Mock.Of<ILogger<GoodreadsListImportListProvider>>());
            var result = await provider.TestAsync(new Dictionary<string, object> { ["ListId"] = 42 });
            Assert.True(result.Success);
            Assert.Equal(2, result.SampleItemCount);
        }

        [Fact]
        public void SettingsSchema_HasListIdField()
        {
            var factory = CreateHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK));
            var provider = new GoodreadsListImportListProvider(factory, Mock.Of<ILogger<GoodreadsListImportListProvider>>());

            Assert.Equal("goodreads-list", provider.ProviderType);
            Assert.Contains(provider.SettingsSchema, f => f.Name == "ListId" && f.Required);
        }

        // -----------------------------------------------------------------------
        // Plumbing helpers
        // -----------------------------------------------------------------------

        private static IHttpClientFactory CreateHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            var handler = new Mock<HttpMessageHandler>(MockBehavior.Strict);
            handler.Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync((HttpRequestMessage req, CancellationToken _) => responder(req));

            var client = new HttpClient(handler.Object);
            var factory = new Mock<IHttpClientFactory>();
            factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(client);
            return factory.Object;
        }
    }
}
