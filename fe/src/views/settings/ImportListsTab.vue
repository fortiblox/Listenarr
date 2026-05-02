<!--
  Listenarr - Audiobook Management System
  Copyright (C) 2024-2026 Listenarr Contributors

  This program is free software: you can redistribute it and/or modify
  it under the terms of the GNU Affero General Public License as published
  by the Free Software Foundation, either version 3 of the License, or
  (at your option) any later version.

  This program is distributed in the hope that it will be useful,
  but WITHOUT ANY WARRANTY; without even the implied warranty of
  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
  GNU Affero General Public License for more details.

  You should have received a copy of the GNU Affero General Public License
  along with this program. If not, see <https://www.gnu.org/licenses/>.
-->
<template>
  <div class="tab-content">
    <div class="import-lists-tab">
      <div class="section-header">
        <h3>
          Import Lists
          <PhSpinner v-if="loading" class="ph-spin small-inline-spinner" />
        </h3>
      </div>

      <LoadingState v-if="loading && importLists.length === 0" message="Loading import lists…" />

      <div v-else-if="importLists.length === 0" class="empty-state">
        <PhBookmarksSimple />
        <p>No import lists configured yet. Add one to auto-import books from a Goodreads list.</p>
      </div>

      <div v-else class="table-wrapper">
        <table class="import-lists-table">
          <thead>
            <tr>
              <th>Name</th>
              <th>Provider</th>
              <th>Status</th>
              <th>Filter Profile</th>
              <th>Quality Profile</th>
              <th class="actions-col">Actions</th>
            </tr>
          </thead>
          <tbody>
            <tr
              v-for="list in importLists"
              :key="list.id"
              :class="{ disabled: !list.isEnabled }"
            >
              <td>
                <div class="name-cell">
                  <strong>{{ list.name }}</strong>
                  <span v-if="!list.isEnabled" class="muted"> (disabled)</span>
                </div>
              </td>
              <td>{{ providerLabel(list.providerType) }}</td>
              <td>
                <div class="status-cell">
                  <Pill v-if="syncingId === list.id" variant="info">syncing…</Pill>
                  <template v-else-if="list.lastError">
                    <Pill variant="error" :title="list.lastError">Failed</Pill>
                    <span class="status-time">{{ formatRelative(list.lastSyncedAt) }}</span>
                  </template>
                  <template v-else-if="list.lastSuccessfulSyncAt">
                    <Pill variant="success">OK</Pill>
                    <span class="status-time">{{ formatRelative(list.lastSuccessfulSyncAt) }}</span>
                  </template>
                  <template v-else>
                    <Pill variant="info">Never synced</Pill>
                  </template>
                </div>
              </td>
              <td>{{ filterProfileName(list.filterProfileId) }}</td>
              <td>{{ qualityProfileName(list.qualityProfileId) }}</td>
              <td class="actions-col">
                <div class="row-actions">
                  <button
                    class="icon-button action-secondary"
                    :title="list.isEnabled ? 'Disable' : 'Enable'"
                    @click="toggleEnabled(list)"
                  >
                    <PhToggleRight v-if="list.isEnabled" />
                    <PhToggleLeft v-else />
                  </button>
                  <button
                    class="icon-button action-secondary"
                    title="Sync now"
                    :disabled="syncingId === list.id"
                    @click="triggerSync(list)"
                  >
                    <PhSpinner v-if="syncingId === list.id" class="ph-spin" />
                    <PhArrowsClockwise v-else />
                  </button>
                  <button
                    class="icon-button action-secondary"
                    title="View logs"
                    @click="viewLogs(list)"
                  >
                    <PhListBullets />
                  </button>
                  <button
                    class="icon-button action-edit"
                    title="Edit"
                    @click="editImportList(list)"
                  >
                    <PhPencil />
                  </button>
                  <button
                    class="icon-button danger action-delete"
                    title="Delete"
                    @click="confirmDelete(list)"
                  >
                    <PhTrash />
                  </button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- Embedded Filter Profiles section -->
      <FilterProfilesSection
        :profiles="filterProfiles"
        :loading="loadingFilterProfiles"
        @refresh="loadFilterProfiles"
      />

      <ImportListFormModal
        :visible="showFormModal"
        :editing-import-list="editingImportList"
        @close="closeFormModal"
        @saved="onImportListSaved"
      />

      <ImportListLogsModal
        :visible="!!logsForList"
        :import-list="logsForList"
        @close="logsForList = null"
      />

      <DeleteConfirmationModal
        :visible="!!importListToDelete"
        title="Delete Import List"
        @close="importListToDelete = null"
        @confirm="executeDelete"
      >
        <p>Are you sure you want to delete the import list <strong>{{ importListToDelete?.name }}</strong>?</p>
        <p>Books previously added by this list will remain in your library.</p>
      </DeleteConfirmationModal>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue'
import {
  PhSpinner,
  PhBookmarksSimple,
  PhToggleRight,
  PhToggleLeft,
  PhArrowsClockwise,
  PhListBullets,
  PhPencil,
  PhTrash,
} from '@phosphor-icons/vue'
import DeleteConfirmationModal from '@/components/feedback/DeleteConfirmationModal.vue'
import ImportListFormModal from '@/components/settings/ImportListFormModal.vue'
import ImportListLogsModal from '@/components/settings/ImportListLogsModal.vue'
import FilterProfilesSection from '@/views/settings/FilterProfilesSection.vue'
import { LoadingState, Pill } from '@/components/base'
import type {
  ImportList,
  FilterProfile,
  QualityProfile,
  ImportListSchema,
} from '@/types'
import {
  getImportLists,
  deleteImportList,
  syncImportList,
  updateImportList,
  getFilterProfiles,
  getQualityProfiles,
  getImportListSchema,
} from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'
import { describeApiError, formatApiError } from '@/utils/apiErrors'

const toast = useToast()

const importLists = ref<ImportList[]>([])
const filterProfiles = ref<FilterProfile[]>([])
const qualityProfiles = ref<QualityProfile[]>([])
const schemas = ref<ImportListSchema[]>([])

const loading = ref(false)
const loadingFilterProfiles = ref(false)
const syncingId = ref<number | null>(null)

const showFormModal = ref(false)
const editingImportList = ref<ImportList | null>(null)
const importListToDelete = ref<ImportList | null>(null)
const logsForList = ref<ImportList | null>(null)

async function loadImportLists(): Promise<void> {
  loading.value = true
  try {
    importLists.value = await getImportLists()
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListsTab',
      operation: 'loadImportLists',
    })
    toast.error('Load failed', formatApiError(error))
  } finally {
    loading.value = false
  }
}

async function loadFilterProfiles(): Promise<void> {
  loadingFilterProfiles.value = true
  try {
    filterProfiles.value = await getFilterProfiles()
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListsTab',
      operation: 'loadFilterProfiles',
    })
    toast.error('Load failed', formatApiError(error))
  } finally {
    loadingFilterProfiles.value = false
  }
}

async function loadReferenceData(): Promise<void> {
  const [qp, sc] = await Promise.allSettled([getQualityProfiles(), getImportListSchema()])
  if (qp.status === 'fulfilled') qualityProfiles.value = qp.value
  if (sc.status === 'fulfilled') schemas.value = sc.value
}

function providerLabel(providerType: string): string {
  return schemas.value.find((s) => s.providerType === providerType)?.displayName ?? providerType
}

function filterProfileName(id: number): string {
  return filterProfiles.value.find((fp) => fp.id === id)?.name ?? `#${id}`
}

function qualityProfileName(id: number): string {
  return qualityProfiles.value.find((p) => p.id === id)?.name ?? `#${id}`
}

function formatRelative(iso?: string | null): string {
  if (!iso) return ''
  const then = new Date(iso).getTime()
  const now = Date.now()
  const s = Math.round((now - then) / 1000)
  if (!Number.isFinite(s)) return ''
  if (s < 60) return `${s}s ago`
  const m = Math.round(s / 60)
  if (m < 60) return `${m}m ago`
  const h = Math.round(m / 60)
  if (h < 24) return `${h}h ago`
  const d = Math.round(h / 24)
  return `${d}d ago`
}

function openAddImportList(): void {
  editingImportList.value = null
  showFormModal.value = true
}

function editImportList(list: ImportList): void {
  editingImportList.value = list
  showFormModal.value = true
}

function closeFormModal(): void {
  showFormModal.value = false
  editingImportList.value = null
}

async function onImportListSaved(): Promise<void> {
  await loadImportLists()
}

function confirmDelete(list: ImportList): void {
  importListToDelete.value = list
}

async function executeDelete(): Promise<void> {
  const target = importListToDelete.value
  if (!target) return
  try {
    await deleteImportList(target.id)
    importLists.value = importLists.value.filter((l) => l.id !== target.id)
    toast.success('Import list', 'Import list deleted')
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListsTab',
      operation: 'deleteImportList',
    })
    toast.error('Delete failed', formatApiError(error))
  } finally {
    importListToDelete.value = null
  }
}

async function toggleEnabled(list: ImportList): Promise<void> {
  const next = !list.isEnabled
  try {
    const updated = await updateImportList(list.id, {
      name: list.name,
      providerType: list.providerType,
      isEnabled: next,
      shouldMonitor: list.shouldMonitor,
      qualityProfileId: list.qualityProfileId,
      filterProfileId: list.filterProfileId,
      rootFolderPath: list.rootFolderPath,
      syncIntervalHours: list.syncIntervalHours,
      settings: list.settings,
    })
    const idx = importLists.value.findIndex((l) => l.id === list.id)
    if (idx !== -1) importLists.value[idx] = updated
    toast.success('Import list', `${list.name} ${next ? 'enabled' : 'disabled'}`)
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListsTab',
      operation: 'toggleImportList',
    })
    toast.error('Toggle failed', formatApiError(error))
  }
}

async function triggerSync(list: ImportList): Promise<void> {
  syncingId.value = list.id
  try {
    await syncImportList(list.id)
    toast.success('Import list', `Sync started for ${list.name}`)
    // Poll once after a short delay so users see updated lastSyncedAt without
    // having to refresh. We intentionally don't spin here; the background
    // worker publishes real progress via server-side logs the user can view
    // explicitly via the logs modal.
    setTimeout(() => void loadImportLists(), 3000)
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListsTab',
      operation: 'syncImportList',
    })

    const described = describeApiError(error)
    if (described.kind === 'conflict') {
      // A sync is already running for this list — either a background sweep or a previous
      // manual trigger. Surface that explicitly so the user doesn't retry forever.
      toast.warning('Sync already in progress', described.message)
    } else if (described.kind === 'unauthorized') {
      toast.error('Session expired', described.message)
    } else {
      toast.error('Sync failed to start', described.message)
    }
  } finally {
    syncingId.value = null
  }
}

function viewLogs(list: ImportList): void {
  logsForList.value = list
}

onMounted(() => {
  void loadImportLists()
  void loadFilterProfiles()
  void loadReferenceData()
})

defineExpose({ openAddImportList })
</script>

<style scoped>
.tab-content {
  animation: fadeIn 0.2s ease;
}

.import-lists-tab {
  width: 100%;
}

.section-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 2rem;
  padding-bottom: 1rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}

.section-header h3 {
  margin: 0;
  color: #fff;
  font-size: 1.5rem;
  font-weight: 500;
}

.small-inline-spinner {
  margin-left: 0.5rem;
  width: 18px;
  height: 18px;
}

.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 3rem;
  text-align: center;
  color: var(--text-secondary, #adb5bd);
  background: var(--background-secondary, #222);
  border-radius: 6px;
  border: 2px dashed var(--border, #333);
}

.empty-state svg {
  font-size: 3rem;
  width: 3rem;
  height: 3rem;
  margin-bottom: 1rem;
  opacity: 0.5;
}

.table-wrapper {
  width: 100%;
  overflow-x: auto;
  background-color: #2a2a2a;
  border: 1px solid rgba(255, 255, 255, 0.08);
  border-radius: 6px;
}

.import-lists-table {
  width: 100%;
  border-collapse: collapse;
  color: var(--text-primary, #fff);
}

.import-lists-table thead th {
  text-align: left;
  padding: 0.75rem 1rem;
  background: rgba(0, 0, 0, 0.3);
  color: var(--text-secondary, #adb5bd);
  font-weight: 500;
  font-size: 0.85rem;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}

.import-lists-table tbody td {
  padding: 0.75rem 1rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  vertical-align: middle;
  font-size: 0.95rem;
}

.import-lists-table tbody tr:last-child td {
  border-bottom: 0;
}

.import-lists-table tbody tr.disabled {
  opacity: 0.55;
}

.actions-col {
  width: 1%;
  white-space: nowrap;
}

.row-actions {
  display: flex;
  gap: 0.4rem;
}

.name-cell strong {
  color: #fff;
}

.name-cell .muted {
  color: var(--text-secondary, #adb5bd);
  font-weight: 400;
  font-size: 0.85rem;
}

.status-cell {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  flex-wrap: wrap;
}

.status-time {
  color: var(--text-secondary, #adb5bd);
  font-size: 0.85rem;
}

@media (max-width: 768px) {
  .import-lists-table thead {
    display: none;
  }

  .import-lists-table tbody td {
    display: block;
    padding: 0.5rem 1rem;
    border-bottom: 0;
  }

  .import-lists-table tbody tr {
    display: block;
    padding: 0.5rem 0;
    border-bottom: 1px solid rgba(255, 255, 255, 0.08);
  }

  .row-actions {
    flex-wrap: wrap;
  }
}
</style>
