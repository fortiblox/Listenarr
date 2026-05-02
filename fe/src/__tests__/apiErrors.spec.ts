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
import { describe, it, expect } from 'vitest'
import { describeApiError, formatApiError } from '@/utils/apiErrors'

function apiError(status: number, body: unknown): Error & { status: number; body: string } {
  const bodyString = typeof body === 'string' ? body : JSON.stringify(body)
  return Object.assign(new Error(`API error: ${status} ${bodyString}`), {
    status,
    body: bodyString,
  })
}

describe('describeApiError', () => {
  it('classifies a 400 with ValidationProblemDetails as validation and flattens fields', () => {
    const err = apiError(400, {
      type: 'https://tools.ietf.org/html/rfc7807',
      title: 'One or more validation errors occurred.',
      status: 400,
      errors: {
        Name: ['Name is required'],
        'TitleExcludePatterns[1]': ["Invalid regex '[': Unterminated [] set."],
      },
    })

    const described = describeApiError(err)

    expect(described.kind).toBe('validation')
    expect(described.fieldErrors).toHaveProperty('Name')
    expect(described.fieldErrors.Name).toEqual(['Name is required'])
    expect(described.fieldErrors['TitleExcludePatterns[1]'][0]).toContain("Invalid regex '['")
    expect(described.message).toContain('Name: Name is required')
  })

  it('classifies a 409 Conflict with a clear message', () => {
    const err = apiError(409, { message: 'Import list 7 is already syncing (since 2026-04-23T12:00:00Z).' })
    const described = describeApiError(err)

    expect(described.kind).toBe('conflict')
    expect(described.message).toContain('already syncing')
  })

  it('classifies a 401 as unauthorized with a session-expired message', () => {
    const err = apiError(401, { message: 'Authentication required' })
    const described = describeApiError(err)

    expect(described.kind).toBe('unauthorized')
    // Use server-provided message when present; fall back to boilerplate when absent.
    expect(described.message.length).toBeGreaterThan(0)
  })

  it('classifies a 403 as forbidden', () => {
    const err = apiError(403, '')
    const described = describeApiError(err)

    expect(described.kind).toBe('forbidden')
    expect(described.message).toContain("don't have permission")
  })

  it('classifies a 404 as not-found', () => {
    const err = apiError(404, '')
    expect(describeApiError(err).kind).toBe('not-found')
  })

  it('treats no-status errors as network', () => {
    const err = new Error('Network error')
    const described = describeApiError(err)

    expect(described.kind).toBe('network')
    expect(described.message).toContain('Network')
  })

  it('prefers server message when 400 is a plain object (not RFC 7807)', () => {
    const err = apiError(400, { message: 'Quality profile 42 does not exist.' })
    const described = describeApiError(err)

    expect(described.kind).toBe('validation')
    expect(described.message).toBe('Quality profile 42 does not exist.')
  })

  it('formatApiError returns the same summary string', () => {
    const err = apiError(409, { message: 'Sync already in progress.' })
    expect(formatApiError(err)).toBe('Sync already in progress.')
  })
})
