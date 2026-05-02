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
  <Modal :visible="visible" size="lg" @close="$emit('close')">
    <template #header>
      <ModalHeader
        :title="`Sync Logs — ${importList?.name ?? ''}`"
        :icon="PhListBullets"
        iconLabel="Sync Logs"
        @close="$emit('close')"
      />
    </template>

    <template #default>
      <ModalBody>
        <LoadingState v-if="loading && logs.length === 0" message="Loading sync logs…" />

        <div v-else-if="logs.length === 0" class="empty-state">
          <PhListBullets />
          <p>No sync logs yet. Click "Sync now" on the import list to trigger a run.</p>
        </div>

        <div v-else class="table-wrapper">
          <table class="logs-table">
            <thead>
              <tr>
                <th>Started</th>
                <th>Duration</th>
                <th>Fetched</th>
                <th>Added</th>
                <th>Exists</th>
                <th>Filtered</th>
                <th>Missed</th>
                <th>Failed</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <template v-for="log in sortedLogs" :key="log.id">
                <tr :class="{ 'row-error': !log.succeeded }">
                  <td>{{ formatDate(log.startedAt) }}</td>
                  <td>{{ formatDuration(log.startedAt, log.completedAt) }}</td>
                  <td class="num">{{ log.fetched }}</td>
                  <td class="num added">{{ log.added }}</td>
                  <td class="num">{{ log.exists }}</td>
                  <td class="num">{{ log.filtered }}</td>
                  <td class="num">{{ log.missed }}</td>
                  <td class="num" :class="{ err: log.failed > 0 }">{{ log.failed }}</td>
                  <td>
                    <Pill v-if="log.succeeded" variant="success">OK</Pill>
                    <Pill v-else variant="error">Failed</Pill>
                  </td>
                </tr>
                <tr v-if="!log.succeeded && log.errorMessage" class="error-row">
                  <td colspan="9">
                    <PhWarning />
                    {{ log.errorMessage }}
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </ModalBody>
    </template>

    <template #footer>
      <ModalFooter :showCancel="true" cancelLabel="Close" @cancel="$emit('close')">
        <button type="button" class="btn btn-info" @click="load" :disabled="loading">
          <PhSpinner v-if="loading" class="ph-spin" />
          <PhArrowsClockwise v-else />
          Refresh
        </button>
      </ModalFooter>
    </template>
  </Modal>
</template>

<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import { Modal, ModalHeader, ModalFooter, ModalBody } from '@/components/feedback'
import { LoadingState, Pill } from '@/components/base'
import {
  PhListBullets,
  PhWarning,
  PhSpinner,
  PhArrowsClockwise,
} from '@phosphor-icons/vue'
import type { ImportList, ImportListSyncLog } from '@/types'
import { getImportListLogs } from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'

interface Props {
  visible: boolean
  importList: ImportList | null
}

interface Emits {
  (e: 'close'): void
}

const props = defineProps<Props>()
defineEmits<Emits>()
const toast = useToast()

const loading = ref(false)
const logs = ref<ImportListSyncLog[]>([])

const sortedLogs = computed<ImportListSyncLog[]>(() =>
  [...logs.value].sort((a, b) => (a.startedAt < b.startedAt ? 1 : a.startedAt > b.startedAt ? -1 : 0)),
)

async function load(): Promise<void> {
  if (!props.importList) return
  loading.value = true
  try {
    logs.value = await getImportListLogs(props.importList.id)
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListLogsModal',
      operation: 'getImportListLogs',
    })
    toast.error('Logs', 'Failed to load sync logs')
  } finally {
    loading.value = false
  }
}

watch(
  () => [props.visible, props.importList?.id] as const,
  ([vis, id]) => {
    if (vis && id) void load()
    if (!vis) logs.value = []
  },
  { immediate: true },
)

function formatDate(iso: string): string {
  if (!iso) return '—'
  const d = new Date(iso)
  return d.toLocaleString()
}

function formatDuration(startIso: string, endIso?: string | null): string {
  if (!startIso) return '—'
  if (!endIso) return 'running…'
  const ms = new Date(endIso).getTime() - new Date(startIso).getTime()
  if (!Number.isFinite(ms) || ms < 0) return '—'
  const s = Math.round(ms / 1000)
  if (s < 60) return `${s}s`
  const m = Math.floor(s / 60)
  const r = s % 60
  return `${m}m ${r}s`
}
</script>

<style scoped>
.table-wrapper {
  width: 100%;
  overflow-x: auto;
}

.logs-table {
  width: 100%;
  border-collapse: collapse;
  color: var(--text-primary, #fff);
  font-size: 0.9rem;
}

.logs-table thead th {
  text-align: left;
  padding: 0.5rem 0.75rem;
  background: rgba(0, 0, 0, 0.3);
  color: var(--text-secondary, #adb5bd);
  font-weight: 500;
  border-bottom: 1px solid var(--border, #333);
}

.logs-table tbody td {
  padding: 0.5rem 0.75rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.05);
  vertical-align: middle;
}

.logs-table tbody td.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
}

.logs-table tbody td.added {
  color: #51cf66;
  font-weight: 600;
}

.logs-table tbody td.err {
  color: #ff6b6b;
  font-weight: 600;
}

.row-error td {
  background: rgba(239, 68, 68, 0.06);
}

.error-row td {
  background: rgba(239, 68, 68, 0.1);
  color: #ff6b6b;
  font-size: 0.85rem;
  padding: 0.4rem 0.75rem;
}

.error-row td svg {
  vertical-align: middle;
  margin-right: 0.4rem;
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
  width: 2.5rem;
  height: 2.5rem;
  opacity: 0.5;
  margin-bottom: 1rem;
}
</style>
