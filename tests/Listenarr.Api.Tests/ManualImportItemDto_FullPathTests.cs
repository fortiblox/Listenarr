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
using Xunit;

namespace Listenarr.Api.Tests
{
    public class ManualImportItemDto_FullPathTests
    {
        [Theory]
        [InlineData("/library/Author/Book/Philip.K..Dick.-.Now.Wait.for.Last.Year.m4b")]
        [InlineData("/library/Author/Book/file.with.many.dots..in.name.mp3")]
        [InlineData("/library/Author/Book/track-01..mp3")]
        [InlineData("/library/Foo Bar..Baz/episode.mp3")]
        public void FullPath_acceptsDoubleDotPunctuationInFilenames(string path)
        {
            var dto = new ManualImportItemDto { FullPath = path };
            Assert.Equal(System.IO.Path.GetFullPath(path), dto.FullPath);
        }

        [Theory]
        [InlineData("/library/../etc/passwd")]
        [InlineData("../escape/file.mp3")]
        [InlineData("/library/Author/../../../escape.mp3")]
        [InlineData("./relative/file.mp3")]
        [InlineData("/library/./Author/Book/file.mp3")]
        public void FullPath_rejectsActualTraversal(string path)
        {
            var dto = new ManualImportItemDto();
            Assert.Throws<System.ArgumentException>(() => dto.FullPath = path);
        }

        [Fact]
        public void FullPath_acceptsNullOrEmpty()
        {
            var dto = new ManualImportItemDto { FullPath = null };
            Assert.Null(dto.FullPath);
            dto.FullPath = "";
            Assert.Null(dto.FullPath);
            dto.FullPath = "   ";
            Assert.Null(dto.FullPath);
        }
    }
}
