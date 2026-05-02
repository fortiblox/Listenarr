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
    /// Return shape for <see cref="IImportListProvider.TestAsync"/>. A successful test returns a
    /// tiny probe result (e.g. a non-zero item count) so the UI can display confirmation.
    /// </summary>
    public sealed class ImportListTestResult
    {
        /// <summary>True iff the provider could reach its upstream and parse at least one entry.</summary>
        public bool Success { get; set; }

        /// <summary>Human-readable message; populated on both success and failure.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// Number of items observed during the probe (usually the first page). Zero is acceptable
        /// for an empty list but often indicates misconfiguration — the UI should surface it.
        /// </summary>
        public int SampleItemCount { get; set; }

        /// <summary>Creates a successful test result with the supplied message + sample count.</summary>
        public static ImportListTestResult Ok(string message, int sampleItemCount)
            => new() { Success = true, Message = message, SampleItemCount = sampleItemCount };

        /// <summary>Creates a failed test result with the supplied message.</summary>
        public static ImportListTestResult Failure(string message)
            => new() { Success = false, Message = message };
    }
}
