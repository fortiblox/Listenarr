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
  <div class="filter-profiles-section">
    <div class="section-header filter-profiles-header">
      <button type="button" class="collapse-toggle" :aria-expanded="open" @click="open = !open">
        <PhCaretRight :class="['caret', { open }]" />
        <h3>Filter Profiles</h3>
        <PhSpinner v-if="loading" class="ph-spin small-inline-spinner" />
        <span class="count">({{ profiles.length }})</span>
      </button>

      <button class="btn btn-primary add-button" type="button" @click="openAddProfile">
        <PhPlus />
        Add Filter Profile
      </button>
    </div>

    <div v-if="open" class="filter-profiles-body">
      <LoadingState v-if="loading && profiles.length === 0" message="Loading filter profiles…" />

      <div v-else-if="profiles.length === 0" class="empty-state small">
        <PhFunnel />
        <p>No filter profiles yet. Add one to control which books get imported.</p>
      </div>

      <div v-else class="table-wrapper">
        <table class="filter-profiles-table">
          <thead>
            <tr>
              <th>Name</th>
              <th>Skip Sets</th>
              <th>Require ASIN</th>
              <th>Deep</th>
              <th>Max/Sync</th>
              <th>Languages</th>
              <th class="actions-col">Actions</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="p in profiles" :key="p.id">
              <td><strong>{{ p.name }}</strong></td>
              <td>
                <Pill v-if="p.skipPartsAndSets" variant="success">Yes</Pill>
                <Pill v-else variant="info">No</Pill>
              </td>
              <td>
                <Pill v-if="p.requireAudibleAsin" variant="success">Yes</Pill>
                <Pill v-else variant="info">No</Pill>
              </td>
              <td>
                <Pill v-if="p.deepFilterEnabled" variant="primary">On</Pill>
                <Pill v-else variant="info">Off</Pill>
              </td>
              <td>{{ p.maxBooksPerSync > 0 ? p.maxBooksPerSync : '∞' }}</td>
              <td>
                <span v-if="p.allowedLanguages.length">{{ p.allowedLanguages.join(', ') }}</span>
                <span v-else class="muted">any</span>
              </td>
              <td class="actions-col">
                <div class="row-actions">
                  <button class="icon-button action-edit" title="Edit" @click="editProfile(p)">
                    <PhPencil />
                  </button>
                  <button
                    class="icon-button danger action-delete"
                    title="Delete"
                    @click="profileToDelete = p"
                  >
                    <PhTrash />
                  </button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <FilterProfileFormModal
      :visible="showFormModal"
      :editing-profile="editingProfile"
      @close="closeForm"
      @saved="onSaved"
    />

    <DeleteConfirmationModal
      :visible="!!profileToDelete"
      title="Delete Filter Profile"
      @close="profileToDelete = null"
      @confirm="executeDelete"
    >
      <p>Are you sure you want to delete <strong>{{ profileToDelete?.name }}</strong>?</p>
      <p>Import lists that currently reference this profile will need to be reassigned.</p>
    </DeleteConfirmationModal>
  </div>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import {
  PhCaretRight,
  PhFunnel,
  PhPencil,
  PhTrash,
  PhPlus,
  PhSpinner,
} from '@phosphor-icons/vue'
import FilterProfileFormModal from '@/components/settings/FilterProfileFormModal.vue'
import DeleteConfirmationModal from '@/components/feedback/DeleteConfirmationModal.vue'
import { LoadingState, Pill } from '@/components/base'
import type { FilterProfile } from '@/types'
import { deleteFilterProfile } from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'

interface Props {
  profiles: FilterProfile[]
  loading: boolean
  defaultOpen?: boolean
}

interface Emits {
  (e: 'refresh'): void
}

const props = withDefaults(defineProps<Props>(), { defaultOpen: true })
const emit = defineEmits<Emits>()
const toast = useToast()

const open = ref(props.defaultOpen)
const showFormModal = ref(false)
const editingProfile = ref<FilterProfile | null>(null)
const profileToDelete = ref<FilterProfile | null>(null)

function openAddProfile(): void {
  editingProfile.value = null
  showFormModal.value = true
  open.value = true
}

function editProfile(p: FilterProfile): void {
  editingProfile.value = p
  showFormModal.value = true
}

function closeForm(): void {
  showFormModal.value = false
  editingProfile.value = null
}

function onSaved(): void {
  emit('refresh')
}

async function executeDelete(): Promise<void> {
  const target = profileToDelete.value
  if (!target) return
  try {
    await deleteFilterProfile(target.id)
    toast.success('Filter profile', 'Filter profile deleted')
    emit('refresh')
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'FilterProfilesSection',
      operation: 'deleteFilterProfile',
    })
    toast.error('Delete failed', (error as Error).message || 'Failed to delete filter profile')
  } finally {
    profileToDelete.value = null
  }
}

defineExpose({ openAddProfile })
</script>

<style scoped>
.filter-profiles-section {
  margin-top: 2.5rem;
}

.filter-profiles-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 1rem;
  padding-bottom: 0.5rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}

.collapse-toggle {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  background: transparent;
  border: 0;
  color: #fff;
  cursor: pointer;
  padding: 0;
}

.collapse-toggle h3 {
  margin: 0;
  color: #fff;
  font-size: 1.25rem;
  font-weight: 500;
}

.caret {
  width: 18px;
  height: 18px;
  color: var(--text-secondary, #adb5bd);
  transition: transform 0.15s;
}

.caret.open {
  transform: rotate(90deg);
}

.count {
  color: var(--text-secondary, #adb5bd);
  font-size: 0.9rem;
}

.small-inline-spinner {
  width: 16px;
  height: 16px;
}

.add-button {
  display: inline-flex;
  align-items: center;
  gap: 0.4rem;
  padding: 0.5rem 0.85rem;
  font-size: 0.9rem;
}

.filter-profiles-body {
  margin-top: 0.5rem;
}

.table-wrapper {
  width: 100%;
  overflow-x: auto;
  background-color: #2a2a2a;
  border: 1px solid rgba(255, 255, 255, 0.08);
  border-radius: 6px;
}

.filter-profiles-table {
  width: 100%;
  border-collapse: collapse;
  color: var(--text-primary, #fff);
  font-size: 0.9rem;
}

.filter-profiles-table thead th {
  text-align: left;
  padding: 0.6rem 0.8rem;
  background: rgba(0, 0, 0, 0.3);
  color: var(--text-secondary, #adb5bd);
  font-weight: 500;
  font-size: 0.8rem;
  text-transform: uppercase;
  letter-spacing: 0.04em;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}

.filter-profiles-table tbody td {
  padding: 0.6rem 0.8rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  vertical-align: middle;
}

.filter-profiles-table tbody tr:last-child td {
  border-bottom: 0;
}

.actions-col {
  width: 1%;
  white-space: nowrap;
}

.row-actions {
  display: flex;
  gap: 0.4rem;
}

.muted {
  color: var(--text-secondary, #adb5bd);
  font-style: italic;
}

.empty-state.small {
  padding: 1.5rem;
}

.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 2rem;
  text-align: center;
  color: var(--text-secondary, #adb5bd);
  background: var(--background-secondary, #222);
  border-radius: 6px;
  border: 2px dashed var(--border, #333);
}

.empty-state svg {
  width: 2rem;
  height: 2rem;
  opacity: 0.5;
  margin-bottom: 0.75rem;
}
</style>
