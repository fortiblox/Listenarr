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
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Listenarr.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddImportLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FilterProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    SeedSlug = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    SkipPartsAndSets = table.Column<bool>(type: "INTEGER", nullable: false),
                    TitleExcludePatternsJson = table.Column<string>(type: "TEXT", nullable: false),
                    AuthorExcludePatternsJson = table.Column<string>(type: "TEXT", nullable: false),
                    RequireAudibleAsin = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeepFilterEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    AllowAbridged = table.Column<bool>(type: "INTEGER", nullable: false),
                    MinRuntimeHours = table.Column<double>(type: "REAL", nullable: false),
                    MaxRuntimeHours = table.Column<double>(type: "REAL", nullable: false),
                    MinPublicationYear = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxPublicationYear = table.Column<int>(type: "INTEGER", nullable: false),
                    AllowedLanguagesJson = table.Column<string>(type: "TEXT", nullable: false),
                    ExcludedPublishersJson = table.Column<string>(type: "TEXT", nullable: false),
                    ExcludedNarratorsJson = table.Column<string>(type: "TEXT", nullable: false),
                    ExcludedGenresJson = table.Column<string>(type: "TEXT", nullable: false),
                    IncludedGenresJson = table.Column<string>(type: "TEXT", nullable: false),
                    MinAudibleRating = table.Column<double>(type: "REAL", nullable: false),
                    MinAudibleNumRatings = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxBooksPerSync = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FilterProfiles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImportLists",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    ProviderType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    ShouldMonitor = table.Column<bool>(type: "INTEGER", nullable: false),
                    QualityProfileId = table.Column<int>(type: "INTEGER", nullable: true),
                    FilterProfileId = table.Column<int>(type: "INTEGER", nullable: true),
                    RootFolderPath = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                    SyncIntervalHours = table.Column<int>(type: "INTEGER", nullable: false),
                    SettingsJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSyncedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastSuccessfulSyncAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportLists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportLists_FilterProfiles_FilterProfileId",
                        column: x => x.FilterProfileId,
                        principalTable: "FilterProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ImportListSyncLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ImportListId = table.Column<int>(type: "INTEGER", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Fetched = table.Column<int>(type: "INTEGER", nullable: false),
                    Added = table.Column<int>(type: "INTEGER", nullable: false),
                    Exists = table.Column<int>(type: "INTEGER", nullable: false),
                    Filtered = table.Column<int>(type: "INTEGER", nullable: false),
                    Missed = table.Column<int>(type: "INTEGER", nullable: false),
                    Failed = table.Column<int>(type: "INTEGER", nullable: false),
                    Succeeded = table.Column<bool>(type: "INTEGER", nullable: false),
                    ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportListSyncLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportListSyncLogs_ImportLists_ImportListId",
                        column: x => x.ImportListId,
                        principalTable: "ImportLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FilterProfiles_Name",
                table: "FilterProfiles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportLists_FilterProfileId",
                table: "ImportLists",
                column: "FilterProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportLists_IsEnabled",
                table: "ImportLists",
                column: "IsEnabled");

            migrationBuilder.CreateIndex(
                name: "IX_ImportLists_LastSyncedAt",
                table: "ImportLists",
                column: "LastSyncedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ImportLists_Name",
                table: "ImportLists",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportListSyncLogs_ImportListId",
                table: "ImportListSyncLogs",
                column: "ImportListId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportListSyncLogs_StartedAt",
                table: "ImportListSyncLogs",
                column: "StartedAt");

            // Partial unique index: at most one row per FilterProfile can claim a given seed slug.
            // User-created profiles (SeedSlug IS NULL) don't participate in the constraint, so
            // the seeder's slug-based identity can never be duplicated or stolen.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX IX_FilterProfiles_SeedSlug " +
                "ON FilterProfiles (SeedSlug) " +
                "WHERE SeedSlug IS NOT NULL;");

            // Partial unique index enforces the single-flight-per-list invariant on sync runs.
            // At most one ImportListSyncLogs row per ImportListId may have CompletedAt IS NULL,
            // which the repository relies on so a second TryBeginSync attempt fails the INSERT
            // with a UNIQUE-constraint violation and the caller sees "already running".
            // SQLite has supported partial indexes since 3.8.0 (2013).
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX IX_ImportListSyncLogs_ActiveByList " +
                "ON ImportListSyncLogs (ImportListId) " +
                "WHERE CompletedAt IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImportListSyncLogs");

            migrationBuilder.DropTable(
                name: "ImportLists");

            migrationBuilder.DropTable(
                name: "FilterProfiles");
        }
    }
}
