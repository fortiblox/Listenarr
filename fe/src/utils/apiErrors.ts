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

/**
 * Shared helper for rendering backend errors in UI toasts/forms. The API throws errors with
 * `.status` and `.body` (raw text — always a string since api.ts does not JSON-parse on error).
 * This helper decodes that text (ValidationProblemDetails / plain message object) and produces:
 *
 * - `kind`: a short code the caller can branch on (`validation` / `conflict` / `unauthorized` /
 *   `forbidden` / `network` / `unknown`).
 * - `message`: a human-readable string suitable for a toast title or body.
 * - `fieldErrors`: per-field messages when the backend returned RFC 7807
 *   `ValidationProblemDetails`, keyed by field name. Empty object when not a validation error.
 *
 * The old `formatApiError(error)` style (returning just a string) is preserved via
 * {@link formatApiError} for callers that only need a toast summary — internally it delegates
 * to {@link describeApiError} so the two views stay in sync.
 */
export type ApiErrorKind =
  | 'validation'
  | 'conflict'
  | 'unauthorized'
  | 'forbidden'
  | 'not-found'
  | 'rate-limited'
  | 'network'
  | 'unknown'

export interface ApiErrorDescription {
  kind: ApiErrorKind
  status?: number
  message: string
  fieldErrors: Record<string, string[]>
}

interface MaybeApiError {
  status?: number
  body?: unknown
  message?: string
}

interface ValidationProblemDetails {
  type?: string
  title?: string
  status?: number
  detail?: string
  errors?: Record<string, string[]>
}

/**
 * Extract structured error context from an API error. Safe for any `unknown` input: non-API
 * errors resolve to `{ kind: 'unknown' }` with a best-effort message.
 */
export function describeApiError(error: unknown): ApiErrorDescription {
  const err = (error ?? {}) as MaybeApiError
  const status = typeof err.status === 'number' ? err.status : undefined
  const parsed = parseBody(err.body)

  const fieldErrors =
    parsed && typeof parsed === 'object' && 'errors' in parsed && parsed.errors
      ? coerceFieldErrors((parsed as ValidationProblemDetails).errors)
      : {}

  const kind = classify(status, fieldErrors)
  const message = buildMessage(kind, status, parsed, err.message, fieldErrors)

  return { kind, status, message, fieldErrors }
}

/**
 * Backward-compatible shortcut — returns just the summary message. Prefer
 * {@link describeApiError} when you need `kind` branching or per-field errors.
 */
export function formatApiError(error: unknown): string {
  return describeApiError(error).message
}

function parseBody(body: unknown): unknown {
  if (typeof body !== 'string') return body ?? null
  if (!body) return null
  try {
    return JSON.parse(body)
  } catch {
    return body
  }
}

function coerceFieldErrors(raw: unknown): Record<string, string[]> {
  if (!raw || typeof raw !== 'object') return {}
  const out: Record<string, string[]> = {}
  for (const [key, value] of Object.entries(raw as Record<string, unknown>)) {
    if (Array.isArray(value)) {
      out[key] = value.filter((v): v is string => typeof v === 'string')
    } else if (typeof value === 'string') {
      out[key] = [value]
    }
  }
  return out
}

function classify(
  status: number | undefined,
  fieldErrors: Record<string, string[]>,
): ApiErrorKind {
  if (status === 400 && Object.keys(fieldErrors).length > 0) return 'validation'
  if (status === 400) return 'validation'
  if (status === 401) return 'unauthorized'
  if (status === 403) return 'forbidden'
  if (status === 404) return 'not-found'
  if (status === 409) return 'conflict'
  if (status === 429) return 'rate-limited'
  if (status === undefined) return 'network'
  return 'unknown'
}

function buildMessage(
  kind: ApiErrorKind,
  status: number | undefined,
  parsed: unknown,
  fallback: string | undefined,
  fieldErrors: Record<string, string[]>,
): string {
  if (kind === 'validation' && Object.keys(fieldErrors).length > 0) {
    const flat = Object.entries(fieldErrors)
      .flatMap(([field, msgs]) => msgs.map((m) => (field ? `${field}: ${m}` : m)))
      .slice(0, 5)
    return flat.join('; ')
  }

  const detail = pickDetailFromParsed(parsed)
  if (detail) return detail

  switch (kind) {
    case 'unauthorized':
      return 'Your session has expired. Please sign in again.'
    case 'forbidden':
      return "You don't have permission to perform this action."
    case 'not-found':
      return 'The requested item was not found.'
    case 'conflict':
      return 'Conflict: another operation is already running, or the item is stale. Reload and try again.'
    case 'rate-limited':
      return 'Too many requests. Please slow down and try again in a moment.'
    case 'network':
      return fallback ?? 'Network error — check your connection and try again.'
    case 'validation':
      return fallback ?? 'The server rejected this request.'
    default:
      return fallback ?? `Request failed${status ? ` (status ${status})` : ''}.`
  }
}

function pickDetailFromParsed(parsed: unknown): string | null {
  if (!parsed || typeof parsed !== 'object') {
    return typeof parsed === 'string' && parsed.length > 0 ? parsed : null
  }
  const obj = parsed as Record<string, unknown>
  if (typeof obj.message === 'string' && obj.message.length > 0) return obj.message
  if (typeof obj.detail === 'string' && obj.detail.length > 0) return obj.detail
  if (typeof obj.title === 'string' && obj.title.length > 0) return obj.title
  if (typeof obj.error === 'string' && obj.error.length > 0) return obj.error
  return null
}
