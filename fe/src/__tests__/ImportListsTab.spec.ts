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
import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'

describe('ImportListsTab', () => {
  beforeEach(() => {
    vi.resetModules()
  })

  it('shows empty state when there are no import lists', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)

    vi.doMock('@/services/api', async (importOriginal) => {
      const actual = await importOriginal()
      return {
        ...(actual as Record<string, unknown>),
        getImportLists: vi.fn().mockResolvedValue([]),
        getFilterProfiles: vi.fn().mockResolvedValue([]),
        getQualityProfiles: vi.fn().mockResolvedValue([]),
        getImportListSchema: vi.fn().mockResolvedValue([]),
      }
    })

    const ImportListsTab = (await import('@/views/settings/ImportListsTab.vue')).default
    const wrapper = mount(ImportListsTab, { global: { plugins: [pinia] } })

    await flushPromises()
    await wrapper.vm.$nextTick()

    expect(wrapper.find('.empty-state').exists()).toBe(true)
    expect(wrapper.text()).toContain('No import lists configured yet')

    wrapper.unmount()
  })

  it('renders rows from the API', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)

    vi.doMock('@/services/api', async (importOriginal) => {
      const actual = await importOriginal()
      return {
        ...(actual as Record<string, unknown>),
        getImportLists: vi.fn().mockResolvedValue([
          {
            id: 1,
            name: 'My Goodreads List',
            providerType: 'GoodreadsList',
            isEnabled: true,
            shouldMonitor: true,
            qualityProfileId: 10,
            filterProfileId: 20,
            rootFolderPath: '/media',
            syncIntervalHours: 24,
            settings: { listId: 12345 },
            lastSyncedAt: null,
            lastSuccessfulSyncAt: null,
            lastError: null,
            createdAt: '2026-04-22T00:00:00Z',
            updatedAt: '2026-04-22T00:00:00Z',
          },
        ]),
        getFilterProfiles: vi.fn().mockResolvedValue([
          {
            id: 20,
            name: 'Default Filter',
            skipPartsAndSets: true,
            titleExcludePatterns: [],
            authorExcludePatterns: [],
            requireAudibleAsin: true,
            deepFilterEnabled: false,
            allowAbridged: false,
            minRuntimeHours: 0,
            maxRuntimeHours: 0,
            minPublicationYear: 0,
            maxPublicationYear: 0,
            allowedLanguages: [],
            excludedPublishers: [],
            excludedNarrators: [],
            excludedGenres: [],
            includedGenres: [],
            minAudibleRating: 0,
            maxBooksPerSync: 0,
            createdAt: '',
            updatedAt: '',
          },
        ]),
        getQualityProfiles: vi.fn().mockResolvedValue([
          { id: 10, name: 'Standard', qualities: [], isDefault: true },
        ]),
        getImportListSchema: vi.fn().mockResolvedValue([
          {
            providerType: 'GoodreadsList',
            displayName: 'Goodreads List',
            settingsFields: [],
          },
        ]),
      }
    })

    const ImportListsTab = (await import('@/views/settings/ImportListsTab.vue')).default
    const wrapper = mount(ImportListsTab, { global: { plugins: [pinia] } })

    await flushPromises()
    await wrapper.vm.$nextTick()

    expect(wrapper.text()).toContain('My Goodreads List')
    expect(wrapper.text()).toContain('Goodreads List')
    expect(wrapper.text()).toContain('Default Filter')
    expect(wrapper.text()).toContain('Standard')

    wrapper.unmount()
  })

  it('calls syncImportList when the Sync button is clicked', async () => {
    const pinia = createPinia()
    setActivePinia(pinia)

    const syncImportListMock = vi.fn().mockResolvedValue({ syncLogId: 99 })

    vi.doMock('@/services/api', async (importOriginal) => {
      const actual = await importOriginal()
      return {
        ...(actual as Record<string, unknown>),
        getImportLists: vi.fn().mockResolvedValue([
          {
            id: 1,
            name: 'My List',
            providerType: 'GoodreadsList',
            isEnabled: true,
            shouldMonitor: true,
            qualityProfileId: 10,
            filterProfileId: 20,
            rootFolderPath: '/media',
            syncIntervalHours: 24,
            settings: {},
            lastSyncedAt: null,
            lastSuccessfulSyncAt: null,
            lastError: null,
            createdAt: '',
            updatedAt: '',
          },
        ]),
        getFilterProfiles: vi.fn().mockResolvedValue([]),
        getQualityProfiles: vi.fn().mockResolvedValue([]),
        getImportListSchema: vi.fn().mockResolvedValue([]),
        syncImportList: syncImportListMock,
      }
    })

    const ImportListsTab = (await import('@/views/settings/ImportListsTab.vue')).default
    const wrapper = mount(ImportListsTab, { global: { plugins: [pinia] } })

    await flushPromises()
    await wrapper.vm.$nextTick()

    const syncButton = wrapper.find('button[title="Sync now"]')
    expect(syncButton.exists()).toBe(true)
    await syncButton.trigger('click')

    expect(syncImportListMock).toHaveBeenCalledWith(1)

    wrapper.unmount()
  })
})
