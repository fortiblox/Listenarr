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
using Listenarr.Api.Models.ImportLists;
using Listenarr.Api.Services.ImportLists;
using Listenarr.Application.Repositories;
using Listenarr.Domain.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Listenarr.Api.Controllers
{
    /// <summary>
    /// REST surface for Import Lists. Follows the Listenarr convention (route segment versioning,
    /// wide exception guard on every action that excludes the canonical three).
    /// </summary>
    [ApiController]
    [Route("api/v{version:apiVersion}/importlist")]
    [Tags("ImportLists")]
    public class ImportListsController : ControllerBase
    {
        /// <summary>Sentinel value written to masked secret fields on read responses.</summary>
        internal const string MaskedSecretSentinel = "";

        private readonly IImportListRepository _importLists;
        private readonly IFilterProfileRepository _filterProfiles;
        private readonly IImportListSyncLogRepository _syncLogs;
        private readonly IImportListSyncService _syncService;
        private readonly IQualityProfileRepository _qualityProfiles;
        private readonly IRootFolderRepository _rootFolders;
        private readonly IEnumerable<IImportListProvider> _providers;
        private readonly ILogger<ImportListsController> _logger;

        public ImportListsController(
            IImportListRepository importLists,
            IFilterProfileRepository filterProfiles,
            IImportListSyncLogRepository syncLogs,
            IImportListSyncService syncService,
            IQualityProfileRepository qualityProfiles,
            IRootFolderRepository rootFolders,
            IEnumerable<IImportListProvider> providers,
            ILogger<ImportListsController> logger)
        {
            _importLists = importLists;
            _filterProfiles = filterProfiles;
            _syncLogs = syncLogs;
            _syncService = syncService;
            _qualityProfiles = qualityProfiles;
            _rootFolders = rootFolders;
            _providers = providers;
            _logger = logger;
        }

        /// <summary>List every configured import list.</summary>
        [HttpGet]
        [ProducesResponseType(typeof(List<ImportListResponse>), StatusCodes.Status200OK)]
        public async Task<ActionResult<List<ImportListResponse>>> GetAll(CancellationToken ct)
        {
            try
            {
                var lists = await _importLists.GetAllAsync(ct);
                var filterProfiles = (await _filterProfiles.GetAllAsync(ct))
                    .ToDictionary(fp => fp.Id, fp => fp.Name);
                var qualityProfiles = (await _qualityProfiles.GetAllAsync())
                    .ToDictionary(qp => qp.Id, qp => qp.Name);
                var providerLookup = BuildProviderLookup();

                return Ok(lists.Select(list => ToResponse(list, filterProfiles, qualityProfiles, providerLookup)).ToList());
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to list import lists");
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>Get a single import list by id.</summary>
        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(ImportListResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ImportListResponse>> GetById(int id, CancellationToken ct)
        {
            try
            {
                var list = await _importLists.GetByIdAsync(id, ct);
                if (list == null)
                {
                    return NotFound();
                }

                return Ok(await BuildResponseAsync(list, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to get import list {Id}", id);
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>Create a new import list.</summary>
        [HttpPost]
        [ProducesResponseType(typeof(ImportListResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<ImportListResponse>> Create(
            [FromBody] CreateImportListRequest request,
            CancellationToken ct)
        {
            if (request == null)
            {
                return BuildValidationProblem("Request body is required.");
            }

            var provider = FindProvider(request.ProviderType);
            var modelState = await ValidateAsync(
                providerType: request.ProviderType,
                name: request.Name,
                filterProfileId: request.FilterProfileId,
                qualityProfileId: request.QualityProfileId,
                rootFolderPath: request.RootFolderPath,
                settings: request.Settings,
                provider: provider,
                existingId: null,
                ct: ct);

            if (!modelState.IsValid)
            {
                return BuildValidationProblem(modelState);
            }

            try
            {
                var list = new ImportList
                {
                    Name = request.Name.Trim(),
                    ProviderType = request.ProviderType.Trim(),
                    IsEnabled = request.IsEnabled,
                    ShouldMonitor = request.ShouldMonitor,
                    QualityProfileId = request.QualityProfileId,
                    FilterProfileId = request.FilterProfileId,
                    RootFolderPath = string.IsNullOrWhiteSpace(request.RootFolderPath) ? null : request.RootFolderPath.Trim(),
                    SyncIntervalHours = request.SyncIntervalHours,
                    Settings = request.Settings ?? new Dictionary<string, object>()
                };

                list = await _importLists.UpsertAsync(list, ct);
                _logger.LogInformation("Created import list '{Name}' (id={Id}, provider={Provider})", list.Name, list.Id, list.ProviderType);

                var response = await BuildResponseAsync(list, ct);
                return CreatedAtAction(nameof(GetById), new { id = list.Id }, response);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to create import list '{Name}'", request?.Name);
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>Update an existing import list.</summary>
        [HttpPut("{id:int}")]
        [ProducesResponseType(typeof(ImportListResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ImportListResponse>> Update(
            int id,
            [FromBody] UpdateImportListRequest request,
            CancellationToken ct)
        {
            if (request == null)
            {
                return BuildValidationProblem("Request body is required.");
            }

            var existing = await _importLists.GetByIdAsync(id, ct);
            if (existing == null)
            {
                return NotFound();
            }

            // ProviderType is immutable after create. The settings bag is provider-specific —
            // Goodreads expects ListId, a future Mdblist provider would expect MdblistName —
            // so rebinding the same dictionary under a different provider would silently
            // corrupt or drop fields. Make the user delete+recreate instead of allowing
            // a silent reinterpret.
            if (!string.Equals(existing.ProviderType, request.ProviderType?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                var ms = new ModelStateDictionary();
                ms.AddModelError(
                    nameof(UpdateImportListRequest.ProviderType),
                    $"ProviderType is immutable on an existing import list (stored '{existing.ProviderType}', submitted '{request.ProviderType}'). Delete and recreate to switch provider.");
                return BuildValidationProblem(ms);
            }

            var provider = FindProvider(request.ProviderType ?? string.Empty);

            // Merge-before-validate: if the caller submitted a blank secret field, reinstate the
            // stored value FIRST, then validate. That way a round-trip of a masked secret passes
            // validation without the UI needing to re-enter the credential.
            var mergedSettings = MergeSettingsPreservingSecrets(existing.Settings, request.Settings ?? new(), provider);

            var modelState = await ValidateAsync(
                providerType: request.ProviderType ?? string.Empty,
                name: request.Name,
                filterProfileId: request.FilterProfileId,
                qualityProfileId: request.QualityProfileId,
                rootFolderPath: request.RootFolderPath,
                settings: mergedSettings,
                provider: provider,
                existingId: id,
                ct: ct);

            if (!modelState.IsValid)
            {
                return BuildValidationProblem(modelState);
            }

            try
            {
                existing.Name = request.Name.Trim();
                existing.ProviderType = request.ProviderType.Trim();
                existing.IsEnabled = request.IsEnabled;
                existing.ShouldMonitor = request.ShouldMonitor;
                existing.QualityProfileId = request.QualityProfileId;
                existing.FilterProfileId = request.FilterProfileId;
                existing.RootFolderPath = string.IsNullOrWhiteSpace(request.RootFolderPath) ? null : request.RootFolderPath.Trim();
                existing.SyncIntervalHours = request.SyncIntervalHours;
                existing.Settings = mergedSettings;

                var updated = await _importLists.UpsertAsync(existing, ct);
                _logger.LogInformation("Updated import list '{Name}' (id={Id})", updated.Name, updated.Id);

                return Ok(await BuildResponseAsync(updated, ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to update import list {Id}", id);
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>Delete an import list. Sync logs cascade-delete at the database level.</summary>
        [HttpDelete("{id:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct)
        {
            try
            {
                var removed = await _importLists.DeleteAsync(id, ct);
                if (!removed)
                {
                    return NotFound();
                }

                return NoContent();
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to delete import list {Id}", id);
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>
        /// Run a provider connectivity test against an unsaved list. The submitted body is
        /// identical to <see cref="Create"/>; nothing is persisted.
        /// </summary>
        [HttpPost("test")]
        [ProducesResponseType(typeof(ImportListTestResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ImportListTestResponse), StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<ImportListTestResponse>> TestDraft(
            [FromBody] CreateImportListRequest request,
            CancellationToken ct)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.ProviderType))
            {
                return BadRequest(new ImportListTestResponse { Success = false, Message = "ProviderType is required." });
            }

            var provider = FindProvider(request.ProviderType);
            if (provider == null)
            {
                return BadRequest(new ImportListTestResponse { Success = false, Message = $"Unknown provider type '{request.ProviderType}'." });
            }

            return await ExecuteTestAsync(provider, request.Settings ?? new Dictionary<string, object>(), ct);
        }

        /// <summary>Test a stored list.</summary>
        [HttpPost("{id:int}/test")]
        [ProducesResponseType(typeof(ImportListTestResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ImportListTestResponse>> Test(int id, CancellationToken ct)
        {
            var list = await _importLists.GetByIdAsync(id, ct);
            if (list == null)
            {
                return NotFound();
            }

            var provider = FindProvider(list.ProviderType);
            if (provider == null)
            {
                return BadRequest(new ImportListTestResponse { Success = false, Message = $"Unknown provider type '{list.ProviderType}'." });
            }

            return await ExecuteTestAsync(provider, list.Settings, ct);
        }

        /// <summary>
        /// Trigger a sync of the list immediately. Runs synchronously here (we're inside the
        /// request pipeline, which already cancels on client disconnect) and returns the log id
        /// + the aggregate counters. Returns 409 if another sync is already in flight for this list.
        /// </summary>
        [HttpPost("{id:int}/sync")]
        [ProducesResponseType(typeof(ImportListSyncResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<ImportListSyncResult>> Sync(int id, CancellationToken ct)
        {
            var list = await _importLists.GetByIdAsync(id, ct);
            if (list == null)
            {
                return NotFound();
            }

            try
            {
                var result = await _syncService.SyncListAsync(id, ct);
                return Ok(result);
            }
            catch (ImportListSyncAlreadyRunningException ex)
            {
                _logger.LogInformation("Rejected concurrent sync for import list {Id}: {Message}", id, ex.Message);
                return Conflict(new { message = ex.Message });
            }
        }

        /// <summary>Return the most recent sync log rows for a list (newest first).</summary>
        [HttpGet("{id:int}/logs")]
        [ProducesResponseType(typeof(List<ImportListSyncLogResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<List<ImportListSyncLogResponse>>> GetLogs(
            int id,
            [FromQuery] int take = 25,
            CancellationToken ct = default)
        {
            var list = await _importLists.GetByIdAsync(id, ct);
            if (list == null)
            {
                return NotFound();
            }

            var logs = await _syncLogs.GetRecentForListAsync(id, take, ct);
            return Ok(logs.Select(ToLogResponse).ToList());
        }

        /// <summary>Describe every registered provider for UI form generation.</summary>
        [HttpGet("schema")]
        [ProducesResponseType(typeof(List<ImportListSchemaResponse>), StatusCodes.Status200OK)]
        public ActionResult<List<ImportListSchemaResponse>> GetSchema()
        {
            var schema = _providers.Select(p => new ImportListSchemaResponse
            {
                ProviderType = p.ProviderType,
                DisplayName = p.DisplayName,
                SettingsFields = p.SettingsSchema
            }).ToList();

            return Ok(schema);
        }

        // -------------------------------------------------------------------------------
        // Helpers
        // -------------------------------------------------------------------------------

        /// <summary>
        /// Full cross-field validation for create/update. Returns a <see cref="ModelStateDictionary"/>
        /// that the action turns into a <c>ValidationProblemDetails</c> 400 response.
        /// </summary>
        private async Task<ModelStateDictionary> ValidateAsync(
            string providerType,
            string name,
            int? filterProfileId,
            int? qualityProfileId,
            string? rootFolderPath,
            IReadOnlyDictionary<string, object>? settings,
            IImportListProvider? provider,
            int? existingId,
            CancellationToken ct)
        {
            var modelState = new ModelStateDictionary();

            // Carry DataAnnotations errors from the auto-populated ModelState.
            foreach (var kvp in ModelState)
            {
                foreach (var err in kvp.Value.Errors)
                {
                    modelState.AddModelError(kvp.Key, err.ErrorMessage);
                }
            }

            if (provider == null)
            {
                modelState.AddModelError(nameof(CreateImportListRequest.ProviderType), $"Unknown provider type '{providerType}'.");
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                var duplicate = await _importLists.GetByNameAsync(name.Trim(), ct);
                if (duplicate != null && duplicate.Id != (existingId ?? -1))
                {
                    modelState.AddModelError(nameof(CreateImportListRequest.Name), $"An import list named '{name}' already exists.");
                }
            }

            if (filterProfileId is int fpid)
            {
                var filter = await _filterProfiles.GetByIdAsync(fpid, ct);
                if (filter == null)
                {
                    modelState.AddModelError(nameof(CreateImportListRequest.FilterProfileId), $"Filter profile {fpid} does not exist.");
                }
            }

            if (qualityProfileId is int qpid)
            {
                var quality = await _qualityProfiles.FindByIdAsync(qpid);
                if (quality == null)
                {
                    modelState.AddModelError(nameof(CreateImportListRequest.QualityProfileId), $"Quality profile {qpid} does not exist.");
                }
            }

            if (!string.IsNullOrWhiteSpace(rootFolderPath))
            {
                var folder = await _rootFolders.GetByPathAsync(rootFolderPath.Trim());
                if (folder == null)
                {
                    modelState.AddModelError(
                        nameof(CreateImportListRequest.RootFolderPath),
                        $"RootFolderPath '{rootFolderPath}' is not a registered root folder. Configure it in Settings → Root Folders first.");
                }
            }

            if (provider != null)
            {
                var settingsErrors = ImportListSettingsValidator.Validate(settings, provider.SettingsSchema);
                foreach (var (field, messages) in settingsErrors)
                {
                    foreach (var message in messages)
                    {
                        modelState.AddModelError($"{nameof(CreateImportListRequest.Settings)}.{field}", message);
                    }
                }
            }

            return modelState;
        }

        /// <summary>
        /// Build a <see cref="BadRequestObjectResult"/> that explicitly carries a
        /// <see cref="ValidationProblemDetails"/> with <see cref="StatusCodes.Status400BadRequest"/>.
        /// <c>ControllerBase.ValidationProblem</c> relies on <c>ProblemDetailsFactory</c> being
        /// wired through <c>HttpContext</c>, which isn't present in unit tests — so we construct
        /// the result directly to keep the contract deterministic everywhere the controller runs.
        /// </summary>
        private static BadRequestObjectResult BuildValidationProblem(ModelStateDictionary modelState)
        {
            return new BadRequestObjectResult(new ValidationProblemDetails(modelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred."
            });
        }

        private static BadRequestObjectResult BuildValidationProblem(string detail)
        {
            return new BadRequestObjectResult(new ValidationProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
                Detail = detail
            });
        }

        private IImportListProvider? FindProvider(string providerType)
        {
            if (string.IsNullOrWhiteSpace(providerType))
            {
                return null;
            }

            return _providers.FirstOrDefault(p =>
                string.Equals(p.ProviderType, providerType, StringComparison.OrdinalIgnoreCase));
        }

        private async Task<ActionResult<ImportListTestResponse>> ExecuteTestAsync(
            IImportListProvider provider,
            Dictionary<string, object> settings,
            CancellationToken ct)
        {
            try
            {
                var result = await provider.TestAsync(settings, ct);
                return Ok(new ImportListTestResponse
                {
                    Success = result.Success,
                    Message = result.Message,
                    SampleItemCount = result.SampleItemCount
                });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Import list test threw unexpectedly for provider {Provider}", provider.ProviderType);
                return Ok(new ImportListTestResponse { Success = false, Message = ex.Message });
            }
        }

        private async Task<ImportListResponse> BuildResponseAsync(ImportList list, CancellationToken ct)
        {
            var filterProfiles = (await _filterProfiles.GetAllAsync(ct)).ToDictionary(fp => fp.Id, fp => fp.Name);
            var qualityProfiles = (await _qualityProfiles.GetAllAsync()).ToDictionary(qp => qp.Id, qp => qp.Name);
            var providerLookup = BuildProviderLookup();

            return ToResponse(list, filterProfiles, qualityProfiles, providerLookup);
        }

        private ProviderLookup BuildProviderLookup()
        {
            var display = _providers
                .GroupBy(p => p.ProviderType, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().DisplayName, StringComparer.OrdinalIgnoreCase);

            var schemas = _providers
                .GroupBy(p => p.ProviderType, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().SettingsSchema, StringComparer.OrdinalIgnoreCase);

            return new ProviderLookup(display, schemas);
        }

        private static ImportListResponse ToResponse(
            ImportList list,
            IReadOnlyDictionary<int, string> filterProfiles,
            IReadOnlyDictionary<int, string> qualityProfiles,
            ProviderLookup providers)
        {
            return new ImportListResponse
            {
                Id = list.Id,
                Name = list.Name,
                ProviderType = list.ProviderType,
                ProviderDisplayName = providers.Display.TryGetValue(list.ProviderType, out var dn) ? dn : null,
                IsEnabled = list.IsEnabled,
                ShouldMonitor = list.ShouldMonitor,
                QualityProfileId = list.QualityProfileId,
                QualityProfileName = list.QualityProfileId is int qpid && qualityProfiles.TryGetValue(qpid, out var qname) ? qname : null,
                FilterProfileId = list.FilterProfileId,
                FilterProfileName = list.FilterProfileId is int fpid && filterProfiles.TryGetValue(fpid, out var fname) ? fname : null,
                RootFolderPath = list.RootFolderPath,
                SyncIntervalHours = list.SyncIntervalHours,
                Settings = MaskSecrets(list.Settings, providers.Schemas.GetValueOrDefault(list.ProviderType)),
                CreatedAt = list.CreatedAt,
                UpdatedAt = list.UpdatedAt,
                LastSyncedAt = list.LastSyncedAt,
                LastSuccessfulSyncAt = list.LastSuccessfulSyncAt,
                LastError = list.LastError
            };
        }

        /// <summary>
        /// Returns a copy of <paramref name="settings"/> with every key flagged
        /// <see cref="ImportListSettingField.IsSecret"/> replaced by
        /// <see cref="MaskedSecretSentinel"/>. Non-secret keys pass through unchanged so the UI
        /// can repopulate a form. Intended for API responses only — never write the masked
        /// value back to the database.
        /// </summary>
        internal static Dictionary<string, object> MaskSecrets(
            IReadOnlyDictionary<string, object> settings,
            IReadOnlyList<ImportListSettingField>? schema)
        {
            var copy = new Dictionary<string, object>(settings);
            if (schema == null || schema.Count == 0)
            {
                return copy;
            }

            var secretFields = new HashSet<string>(
                schema.Where(f => f.IsSecret).Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            if (secretFields.Count == 0)
            {
                return copy;
            }

            foreach (var key in copy.Keys.ToList())
            {
                if (secretFields.Contains(key))
                {
                    copy[key] = MaskedSecretSentinel;
                }
            }

            return copy;
        }

        /// <summary>
        /// Merge update-path settings: caller submissions win EXCEPT for fields flagged
        /// <see cref="ImportListSettingField.IsSecret"/> in the provider schema, where a blank
        /// submission means "keep the stored value" (the UI never re-sends a masked secret).
        /// Unknown keys the caller didn't submit are preserved so a UI that doesn't know about
        /// newer fields won't accidentally clear them.
        /// </summary>
        internal static Dictionary<string, object> MergeSettingsPreservingSecrets(
            IReadOnlyDictionary<string, object> stored,
            IReadOnlyDictionary<string, object> submitted,
            IImportListProvider? provider)
        {
            var merged = new Dictionary<string, object>(submitted);

            var secrets = new HashSet<string>(
                provider?.SettingsSchema.Where(f => f.IsSecret).Select(f => f.Name)
                    ?? Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);

            foreach (var kvp in stored)
            {
                if (!merged.TryGetValue(kvp.Key, out var submittedValue))
                {
                    merged[kvp.Key] = kvp.Value;
                    continue;
                }

                if (secrets.Contains(kvp.Key) && IsBlankString(submittedValue))
                {
                    merged[kvp.Key] = kvp.Value;
                }
            }

            return merged;
        }

        private static bool IsBlankString(object? value)
        {
            return value switch
            {
                null => true,
                string s => string.IsNullOrEmpty(s),
                System.Text.Json.JsonElement je when je.ValueKind == System.Text.Json.JsonValueKind.String
                    => string.IsNullOrEmpty(je.GetString()),
                System.Text.Json.JsonElement je when je.ValueKind == System.Text.Json.JsonValueKind.Null => true,
                _ => false
            };
        }

        private static ImportListSyncLogResponse ToLogResponse(ImportListSyncLog log)
        {
            return new ImportListSyncLogResponse
            {
                Id = log.Id,
                ImportListId = log.ImportListId,
                StartedAt = log.StartedAt,
                CompletedAt = log.CompletedAt,
                Fetched = log.Fetched,
                Added = log.Added,
                Exists = log.Exists,
                Filtered = log.Filtered,
                Missed = log.Missed,
                Failed = log.Failed,
                Succeeded = log.Succeeded,
                ErrorMessage = log.ErrorMessage
            };
        }

        private sealed record ProviderLookup(
            IReadOnlyDictionary<string, string> Display,
            IReadOnlyDictionary<string, IReadOnlyList<ImportListSettingField>> Schemas);
    }
}
