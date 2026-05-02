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
using System;
using System.IO;
using System.Threading.Tasks;
using Listenarr.Api.Services;
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;
using Listenarr.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Listenarr.Api.Tests
{
    /// <summary>
    /// Regression coverage for the ImportService destination-resolution cascade. A fresh
    /// install with configured RootFolders but an empty <c>ApplicationSettings.OutputPath</c>
    /// previously routed imports to a relative <c>./completed</c> path that the file-mover
    /// could not create from the container cwd — producing "NoImportableFiles" across every
    /// completed download. ImportService now consults <see cref="IRootFolderRepository"/>
    /// before falling back; these tests pin the three resolution branches.
    /// </summary>
    public class ImportServiceRootFolderFallbackTests
    {
        private static ServiceProvider BuildProvider(
            string tempDbSuffix,
            Action<IServiceCollection> extra)
        {
            return TestServiceFactory.BuildServiceProvider(services =>
            {
                var options = new DbContextOptionsBuilder<ListenArrDbContext>()
                    .UseInMemoryDatabase($"import-rf-{tempDbSuffix}-{Guid.NewGuid():N}")
                    .Options;

                services.AddSingleton<IFileNamingService>(
                    new FileNamingService(new TestConfigurationService(), new NullLogger<FileNamingService>()));
                services.AddSingleton<IMetadataService>(new Mock<IMetadataService>().Object);

                services.AddSingleton<IImportService>(sp => new ImportService(
                    new AudiobookRepository(new ListenArrDbContext(options)),
                    sp.GetRequiredService<IServiceScopeFactory>(),
                    sp.GetRequiredService<IFileNamingService>(),
                    sp.GetService<IMetadataService>(),
                    new NullLogger<ImportService>()));

                extra(services);
            });
        }

        [Fact]
        public async Task ImportSingleFile_UsesDefaultRootFolder_WhenOutputPathEmpty()
        {
            var outputRoot = Path.Join(Path.GetTempPath(), $"rf-default-{Guid.NewGuid():N}");
            Directory.CreateDirectory(outputRoot);
            var sourceDir = Path.Join(Path.GetTempPath(), $"rf-default-src-{Guid.NewGuid():N}");
            Directory.CreateDirectory(sourceDir);
            var src = Path.Join(sourceDir, "audiobook.m4b");
            await File.WriteAllTextAsync(src, "dummy audio payload");

            var rootFolders = new Mock<IRootFolderRepository>();
            rootFolders.Setup(r => r.GetDefaultAsync())
                .ReturnsAsync(new RootFolder { Id = 1, Name = "Library", Path = outputRoot, IsDefault = true });

            using var provider = BuildProvider("default", services =>
                services.AddSingleton<IRootFolderRepository>(rootFolders.Object));

            var settings = new ApplicationSettings
            {
                OutputPath = null,
                CompletedFileAction = "Copy",
                EnableMetadataProcessing = false,
                FolderNamingPattern = "{Author}/{Title}",
                FileNamingPattern = "{Author}/{Title}"
            };

            var result = await provider.GetRequiredService<IImportService>()
                .ImportSingleFileAsync("test-download", audiobookId: null, src, settings);

            Assert.True(result.Success, $"Expected success, got failure. Message={result.Message} SkippedReason={result.SkippedReason}");
            Assert.StartsWith(outputRoot, result.FinalPath!);

            TryDelete(outputRoot);
            TryDelete(sourceDir);
        }

        [Fact]
        public async Task ImportSingleFile_UsesFirstRootFolder_WhenNoDefaultMarked()
        {
            var outputRoot = Path.Join(Path.GetTempPath(), $"rf-any-{Guid.NewGuid():N}");
            Directory.CreateDirectory(outputRoot);
            var sourceDir = Path.Join(Path.GetTempPath(), $"rf-any-src-{Guid.NewGuid():N}");
            Directory.CreateDirectory(sourceDir);
            var src = Path.Join(sourceDir, "audiobook.m4b");
            await File.WriteAllTextAsync(src, "dummy");

            var rootFolders = new Mock<IRootFolderRepository>();
            rootFolders.Setup(r => r.GetDefaultAsync()).ReturnsAsync((RootFolder?)null);
            rootFolders.Setup(r => r.GetAllAsync())
                .ReturnsAsync(new System.Collections.Generic.List<RootFolder>
                {
                    new() { Id = 1, Name = "Library", Path = outputRoot, IsDefault = false }
                });

            using var provider = BuildProvider("any", services =>
                services.AddSingleton<IRootFolderRepository>(rootFolders.Object));

            var settings = new ApplicationSettings
            {
                OutputPath = null,
                CompletedFileAction = "Copy",
                EnableMetadataProcessing = false,
                FolderNamingPattern = "{Author}/{Title}",
                FileNamingPattern = "{Author}/{Title}"
            };

            var result = await provider.GetRequiredService<IImportService>()
                .ImportSingleFileAsync("test-download", audiobookId: null, src, settings);

            Assert.True(result.Success, $"Message={result.Message} SkippedReason={result.SkippedReason}");
            Assert.StartsWith(outputRoot, result.FinalPath!);

            TryDelete(outputRoot);
            TryDelete(sourceDir);
        }

        [Fact]
        public async Task ImportSingleFile_PrefersSettingsOutputPath_OverRootFolders()
        {
            var operatorRoot = Path.Join(Path.GetTempPath(), $"rf-operator-{Guid.NewGuid():N}");
            Directory.CreateDirectory(operatorRoot);
            var sourceDir = Path.Join(Path.GetTempPath(), $"rf-operator-src-{Guid.NewGuid():N}");
            Directory.CreateDirectory(sourceDir);
            var src = Path.Join(sourceDir, "audiobook.m4b");
            await File.WriteAllTextAsync(src, "dummy");

            var rootFolders = new Mock<IRootFolderRepository>(MockBehavior.Strict);
            // Must never be consulted when OutputPath is explicitly set.

            using var provider = BuildProvider("operator", services =>
                services.AddSingleton<IRootFolderRepository>(rootFolders.Object));

            var settings = new ApplicationSettings
            {
                OutputPath = operatorRoot,
                CompletedFileAction = "Copy",
                EnableMetadataProcessing = false,
                FolderNamingPattern = "{Author}/{Title}",
                FileNamingPattern = "{Author}/{Title}"
            };

            var result = await provider.GetRequiredService<IImportService>()
                .ImportSingleFileAsync("test-download", audiobookId: null, src, settings);

            Assert.True(result.Success);
            Assert.StartsWith(operatorRoot, result.FinalPath!);
            rootFolders.VerifyNoOtherCalls();

            TryDelete(operatorRoot);
            TryDelete(sourceDir);
        }

        private static void TryDelete(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
            catch { /* test cleanup best-effort */ }
        }
    }
}
