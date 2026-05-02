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
    /// <summary>CRUD controller for reusable <see cref="FilterProfile"/> rows.</summary>
    [ApiController]
    [Route("api/v{version:apiVersion}/filterprofile")]
    [Tags("ImportLists")]
    public class FilterProfilesController : ControllerBase
    {
        /// <summary>Canonical name of the seeded Readarr-parity profile.</summary>
        public const string ReadarrParityName = "readarr-parity";

        /// <summary>Canonical name of the seeded audiobook-strict profile.</summary>
        public const string AudiobookStrictName = "audiobook-strict";

        private readonly IFilterProfileRepository _repo;
        private readonly ILogger<FilterProfilesController> _logger;

        public FilterProfilesController(
            IFilterProfileRepository repo,
            ILogger<FilterProfilesController> logger)
        {
            _repo = repo;
            _logger = logger;
        }

        /// <summary>List every filter profile.</summary>
        [HttpGet]
        [ProducesResponseType(typeof(List<FilterProfileResponse>), StatusCodes.Status200OK)]
        public async Task<ActionResult<List<FilterProfileResponse>>> GetAll(CancellationToken ct)
        {
            try
            {
                var profiles = await _repo.GetAllAsync(ct);
                return Ok(profiles.Select(ToResponse).ToList());
            }
            catch (Exception ex) when (ex is not OperationCanceledException && ex is not OutOfMemoryException && ex is not StackOverflowException)
            {
                _logger.LogError(ex, "Failed to list filter profiles");
                return StatusCode(StatusCodes.Status500InternalServerError, "Internal server error");
            }
        }

        /// <summary>Get a filter profile by id.</summary>
        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(FilterProfileResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<FilterProfileResponse>> GetById(int id, CancellationToken ct)
        {
            var profile = await _repo.GetByIdAsync(id, ct);
            if (profile == null)
            {
                return NotFound();
            }

            return Ok(ToResponse(profile));
        }

        /// <summary>Convenience: return the seeded <c>readarr-parity</c> profile if present.</summary>
        [HttpGet("default")]
        [ProducesResponseType(typeof(FilterProfileResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<FilterProfileResponse>> GetDefault(CancellationToken ct)
        {
            var profile = await _repo.GetByNameAsync(ReadarrParityName, ct);
            if (profile == null)
            {
                return NotFound();
            }

            return Ok(ToResponse(profile));
        }

        /// <summary>Create a new filter profile.</summary>
        [HttpPost]
        [ProducesResponseType(typeof(FilterProfileResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<FilterProfileResponse>> Create(
            [FromBody] CreateFilterProfileRequest request,
            CancellationToken ct)
        {
            if (request == null)
            {
                return BuildValidationProblem("Request body is required.");
            }

            var modelState = await ValidateAsync(request, existingId: null, ct);
            if (!modelState.IsValid)
            {
                return BuildValidationProblem(modelState);
            }

            var profile = ApplyRequestFields(new FilterProfile(), request);
            profile = await _repo.UpsertAsync(profile, ct);
            _logger.LogInformation("Created filter profile '{Name}' (id={Id})", profile.Name, profile.Id);
            return CreatedAtAction(nameof(GetById), new { id = profile.Id }, ToResponse(profile));
        }

        /// <summary>Update an existing filter profile.</summary>
        [HttpPut("{id:int}")]
        [ProducesResponseType(typeof(FilterProfileResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<FilterProfileResponse>> Update(
            int id,
            [FromBody] UpdateFilterProfileRequest request,
            CancellationToken ct)
        {
            var profile = await _repo.GetByIdAsync(id, ct);
            if (profile == null)
            {
                return NotFound();
            }

            if (request == null)
            {
                return BuildValidationProblem("Request body is required.");
            }

            var modelState = await ValidateAsync(request, existingId: id, ct);
            if (!modelState.IsValid)
            {
                return BuildValidationProblem(modelState);
            }

            ApplyRequestFields(profile, request);
            profile = await _repo.UpsertAsync(profile, ct);
            return Ok(ToResponse(profile));
        }

        /// <summary>Delete a filter profile.</summary>
        /// <remarks>
        /// Seeded profiles (carrying a non-null <see cref="FilterProfile.SeedSlug"/>) cannot be
        /// deleted — returns <c>409 Conflict</c>. The seeder would just recreate them on next
        /// startup under a new <see cref="FilterProfile.Id"/>, and any <see cref="ImportList"/>
        /// rows still referencing the old Id would orphan. Operators who want a seeded profile
        /// "gone" should rename it or empty its rules; either mutation is rename-safe because
        /// the seeder keys off slug, not name.
        /// </remarks>
        [HttpDelete("{id:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<IActionResult> Delete(int id, CancellationToken ct)
        {
            var existing = await _repo.GetByIdAsync(id, ct);
            if (existing == null)
            {
                return NotFound();
            }

            if (!string.IsNullOrWhiteSpace(existing.SeedSlug))
            {
                return Conflict(new
                {
                    message = $"Filter profile '{existing.Name}' is system-seeded (slug '{existing.SeedSlug}') and cannot be deleted. Rename or empty its rules instead."
                });
            }

            var removed = await _repo.DeleteAsync(id, ct);
            if (!removed)
            {
                return NotFound();
            }

            return NoContent();
        }

        /// <summary>
        /// Cross-field validation that the DataAnnotations on the DTO can't express:
        /// name uniqueness, runtime min ≤ max, year min ≤ max, and compile-testing every user
        /// regex so a malformed pattern can't make it to the sync hot path.
        /// </summary>
        /// <summary>
        /// Build a deterministic 400 response carrying <see cref="ValidationProblemDetails"/>.
        /// See <c>ImportListsController.BuildValidationProblem</c> for the rationale —
        /// <c>ControllerBase.ValidationProblem</c> relies on runtime-only
        /// <c>ProblemDetailsFactory</c> wiring that unit tests don't provide.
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

        private async Task<ModelStateDictionary> ValidateAsync(
            IFilterProfileRequest request,
            int? existingId,
            CancellationToken ct)
        {
            var modelState = new ModelStateDictionary();

            // Surface DataAnnotations results. ApiController auto-returns 400 on invalid
            // ModelState already, but we build one explicitly so we can merge cross-field errors.
            foreach (var kvp in ModelState)
            {
                foreach (var err in kvp.Value.Errors)
                {
                    modelState.AddModelError(kvp.Key, err.ErrorMessage);
                }
            }

            var duplicate = await _repo.GetByNameAsync(request.Name.Trim(), ct);
            if (duplicate != null && duplicate.Id != (existingId ?? -1))
            {
                modelState.AddModelError(nameof(request.Name), $"Filter profile '{request.Name}' already exists.");
            }

            if (request.MaxRuntimeHours > 0 && request.MinRuntimeHours > request.MaxRuntimeHours)
            {
                modelState.AddModelError(nameof(request.MinRuntimeHours), "MinRuntimeHours must be ≤ MaxRuntimeHours.");
            }

            if (request.MaxPublicationYear > 0 && request.MinPublicationYear > request.MaxPublicationYear)
            {
                modelState.AddModelError(nameof(request.MinPublicationYear), "MinPublicationYear must be ≤ MaxPublicationYear.");
            }

            foreach (var (index, pattern, error) in FilterEvaluator.ValidatePatterns(request.TitleExcludePatterns ?? new List<string>()))
            {
                modelState.AddModelError(
                    $"{nameof(IFilterProfileRequest.TitleExcludePatterns)}[{index}]",
                    $"Invalid regex '{pattern}': {error}");
            }

            foreach (var (index, pattern, error) in FilterEvaluator.ValidatePatterns(request.AuthorExcludePatterns ?? new List<string>()))
            {
                modelState.AddModelError(
                    $"{nameof(IFilterProfileRequest.AuthorExcludePatterns)}[{index}]",
                    $"Invalid regex '{pattern}': {error}");
            }

            return modelState;
        }

        private static FilterProfile ApplyRequestFields(FilterProfile target, IFilterProfileRequest request)
        {
            target.Name = request.Name.Trim();
            target.SkipPartsAndSets = request.SkipPartsAndSets;
            target.TitleExcludePatterns = request.TitleExcludePatterns ?? new List<string>();
            target.AuthorExcludePatterns = request.AuthorExcludePatterns ?? new List<string>();
            target.RequireAudibleAsin = request.RequireAudibleAsin;
            target.DeepFilterEnabled = request.DeepFilterEnabled;
            target.AllowAbridged = request.AllowAbridged;
            target.MinRuntimeHours = request.MinRuntimeHours;
            target.MaxRuntimeHours = request.MaxRuntimeHours;
            target.MinPublicationYear = request.MinPublicationYear;
            target.MaxPublicationYear = request.MaxPublicationYear;
            target.AllowedLanguages = request.AllowedLanguages ?? new List<string>();
            target.ExcludedPublishers = request.ExcludedPublishers ?? new List<string>();
            target.ExcludedNarrators = request.ExcludedNarrators ?? new List<string>();
            target.ExcludedGenres = request.ExcludedGenres ?? new List<string>();
            target.IncludedGenres = request.IncludedGenres ?? new List<string>();
            target.MinAudibleRating = request.MinAudibleRating;
            target.MinAudibleNumRatings = request.MinAudibleNumRatings;
            target.MaxBooksPerSync = request.MaxBooksPerSync;
            return target;
        }

        private static FilterProfileResponse ToResponse(FilterProfile profile)
        {
            return new FilterProfileResponse
            {
                Id = profile.Id,
                Name = profile.Name,
                SeedSlug = profile.SeedSlug,
                SkipPartsAndSets = profile.SkipPartsAndSets,
                TitleExcludePatterns = profile.TitleExcludePatterns,
                AuthorExcludePatterns = profile.AuthorExcludePatterns,
                RequireAudibleAsin = profile.RequireAudibleAsin,
                DeepFilterEnabled = profile.DeepFilterEnabled,
                AllowAbridged = profile.AllowAbridged,
                MinRuntimeHours = profile.MinRuntimeHours,
                MaxRuntimeHours = profile.MaxRuntimeHours,
                MinPublicationYear = profile.MinPublicationYear,
                MaxPublicationYear = profile.MaxPublicationYear,
                AllowedLanguages = profile.AllowedLanguages,
                ExcludedPublishers = profile.ExcludedPublishers,
                ExcludedNarrators = profile.ExcludedNarrators,
                ExcludedGenres = profile.ExcludedGenres,
                IncludedGenres = profile.IncludedGenres,
                MinAudibleRating = profile.MinAudibleRating,
                MinAudibleNumRatings = profile.MinAudibleNumRatings,
                MaxBooksPerSync = profile.MaxBooksPerSync,
                CreatedAt = profile.CreatedAt,
                UpdatedAt = profile.UpdatedAt
            };
        }
    }
}
