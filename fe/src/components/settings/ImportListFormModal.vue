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
  <Modal :visible="visible" size="lg" @close="closeModal">
    <template #header>
      <ModalHeader
        :title="editingImportList ? 'Edit Import List' : 'Add Import List'"
        :icon="PhBookmarksSimple"
        iconLabel="Import List"
        @close="closeModal"
      />
    </template>

    <template #default>
      <ModalForm :submitting="saving" @submit="handleSubmit">
        <ModalBody>
          <!-- Activation -->
          <FormSection title="Activation" :icon="PhToggleRight">
            <CheckboxCard
              v-model="formData.isEnabled"
              title="Enabled"
              description="Run this import list on the configured schedule"
            />
            <CheckboxCard
              v-model="formData.shouldMonitor"
              title="Monitor Added Books"
              description="Newly added books are marked monitored (queued for search)"
            />
          </FormSection>

          <!-- Basic Information -->
          <FormSection title="Basic Information" :icon="PhInfo">
            <FormRow label="Name *" labelFor="il-name">
              <input
                id="il-name"
                v-model="formData.name"
                type="text"
                required
                placeholder="e.g., My Want-to-Read Shelf"
                autocomplete="off"
              />
            </FormRow>

            <FormRow label="Provider *" labelFor="il-provider" help="Source that supplies items for this import list.">
              <select
                id="il-provider"
                v-model="formData.providerType"
                :disabled="!!editingImportList"
                required
              >
                <option v-if="schemas.length === 0" value="">Loading providers…</option>
                <option v-for="s in schemas" :key="s.providerType" :value="s.providerType">
                  {{ s.displayName }}
                </option>
              </select>
            </FormRow>

            <FormRow
              label="Sync Interval (hours) *"
              labelFor="il-sync-interval"
              help="How often the list is polled. Default: 24 hours."
            >
              <input
                id="il-sync-interval"
                v-model.number="formData.syncIntervalHours"
                type="number"
                min="1"
                max="720"
                required
              />
            </FormRow>
          </FormSection>

          <!-- Destination -->
          <FormSection title="Destination" :icon="PhFolder">
            <FormRow label="Root Folder *" labelFor="il-root">
              <select
                id="il-root"
                v-model="formData.rootFolderPath"
                required
              >
                <option value="">Select a root folder…</option>
                <option
                  v-for="f in rootFolders"
                  :key="f.id"
                  :value="f.path"
                >
                  {{ f.name }} — {{ f.path }}
                </option>
              </select>
            </FormRow>

            <FormRow label="Quality Profile *" labelFor="il-quality">
              <select id="il-quality" v-model.number="formData.qualityProfileId" required>
                <option :value="0">Select a quality profile…</option>
                <option
                  v-for="p in qualityProfiles"
                  :key="p.id"
                  :value="p.id"
                >
                  {{ p.name }}<template v-if="p.isDefault"> (default)</template>
                </option>
              </select>
            </FormRow>

            <FormRow
              label="Filter Profile *"
              labelFor="il-filter"
              help="Controls which items are kept vs skipped after fetching."
            >
              <select id="il-filter" v-model.number="formData.filterProfileId" required>
                <option :value="0">Select a filter profile…</option>
                <option
                  v-for="fp in filterProfiles"
                  :key="fp.id"
                  :value="fp.id"
                >
                  {{ fp.name }}
                </option>
              </select>
            </FormRow>
          </FormSection>

          <!-- Per-provider settings -->
          <FormSection
            v-if="selectedSchema"
            :title="`${selectedSchema.displayName} Settings`"
            :icon="PhGear"
          >
            <!--
              v1: Goodreads List is the only provider. For forward-compat we
              render the schema-driven fields here. The field matrix is fully
              data-driven; new providers just need a backend schema entry.
            -->
            <FormRow
              v-for="field in selectedSchema.settingsFields"
              :key="field.name"
              :label="field.label + (field.required ? ' *' : '')"
              :labelFor="`il-setting-${field.name}`"
              :help="field.helpText"
            >
              <input
                v-if="field.type === 'int'"
                :id="`il-setting-${field.name}`"
                :value="(formData.settings[field.name] as number | undefined) ?? ''"
                @input="onSettingInput(field, ($event.target as HTMLInputElement).value)"
                type="number"
                :required="field.required"
              />

              <select
                v-else-if="field.type === 'select'"
                :id="`il-setting-${field.name}`"
                :value="String(formData.settings[field.name] ?? '')"
                @change="onSettingInput(field, ($event.target as HTMLSelectElement).value)"
                :required="field.required"
              >
                <option value="" disabled>Select…</option>
                <option
                  v-for="opt in field.options"
                  :key="String(opt.value)"
                  :value="String(opt.value)"
                >
                  {{ opt.label }}
                </option>
              </select>

              <Checkbox
                v-else-if="field.type === 'bool'"
                :modelValue="!!formData.settings[field.name]"
                @update:modelValue="(v: boolean) => (formData.settings[field.name] = v)"
              >
                {{ field.label }}
              </Checkbox>

              <input
                v-else
                :id="`il-setting-${field.name}`"
                :value="(formData.settings[field.name] as string | undefined) ?? ''"
                @input="onSettingInput(field, ($event.target as HTMLInputElement).value)"
                type="text"
                :required="field.required"
              />
            </FormRow>
          </FormSection>

          <!-- Test result banner -->
          <div v-if="testResult" class="test-result" :class="{ ok: testResult.succeeded, bad: !testResult.succeeded }">
            <div class="test-result-header">
              <PhCheckCircle v-if="testResult.succeeded" />
              <PhXCircle v-else />
              <strong v-if="testResult.succeeded">
                Test passed — {{ testResult.sampleItems.length }} sample item(s) fetched
              </strong>
              <strong v-else>Test failed</strong>
            </div>
            <p v-if="!testResult.succeeded && testResult.errorMessage" class="test-error">
              {{ testResult.errorMessage }}
            </p>
            <ul v-if="testResult.succeeded && testResult.sampleItems.length" class="sample-list">
              <li v-for="(s, i) in testResult.sampleItems.slice(0, 5)" :key="i">
                <span class="sample-title">{{ s.title }}</span>
                <span class="sample-author">— {{ s.author }}</span>
              </li>
              <li v-if="testResult.sampleItems.length > 5" class="more">
                +{{ testResult.sampleItems.length - 5 }} more…
              </li>
            </ul>
          </div>
        </ModalBody>
      </ModalForm>
    </template>

    <template #footer>
      <ModalFooter
        :showCancel="true"
        :showTest="true"
        :showSave="true"
        :testing="testing"
        :saving="saving"
        @cancel="closeModal"
        @test="handleTest"
        @save="handleSubmit"
      />
    </template>
  </Modal>
</template>

<script setup lang="ts">
import { ref, computed, watch, onMounted } from 'vue'
import { Modal, ModalHeader, ModalFooter, ModalBody, ModalForm } from '@/components/feedback'
import FormSection from '@/components/settings/FormSection.vue'
import FormRow from '@/components/settings/FormRow.vue'
import CheckboxCard from '@/components/settings/CheckboxCard.vue'
import Checkbox from '@/components/form/Checkbox.vue'
import {
  PhBookmarksSimple,
  PhToggleRight,
  PhInfo,
  PhFolder,
  PhGear,
  PhCheckCircle,
  PhXCircle,
} from '@phosphor-icons/vue'
import type {
  ImportList,
  ImportListSchema,
  ImportListSettingField,
  ImportListTestResponse,
  CreateImportListRequest,
  FilterProfile,
  QualityProfile,
  RootFolder,
} from '@/types'
import {
  createImportList,
  updateImportList,
  testImportList,
  getImportListSchema,
  getFilterProfiles,
  getQualityProfiles,
  apiService,
} from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'
import { describeApiError } from '@/utils/apiErrors'

interface Props {
  visible: boolean
  editingImportList: ImportList | null
}

interface Emits {
  (e: 'close'): void
  (e: 'saved'): void
}

const props = defineProps<Props>()
const emit = defineEmits<Emits>()
const toast = useToast()

const saving = ref(false)
const testing = ref(false)

const schemas = ref<ImportListSchema[]>([])
const filterProfiles = ref<FilterProfile[]>([])
const qualityProfiles = ref<QualityProfile[]>([])
const rootFolders = ref<RootFolder[]>([])
const testResult = ref<ImportListTestResponse | null>(null)

const DEFAULT_FORM_DATA: CreateImportListRequest = {
  name: '',
  providerType: '',
  isEnabled: true,
  shouldMonitor: true,
  qualityProfileId: 0,
  filterProfileId: 0,
  rootFolderPath: '',
  syncIntervalHours: 24,
  settings: {},
}

const formData = ref<CreateImportListRequest>({ ...DEFAULT_FORM_DATA, settings: {} })

const selectedSchema = computed<ImportListSchema | null>(() =>
  schemas.value.find((s) => s.providerType === formData.value.providerType) ?? null,
)

function resetForm(): void {
  formData.value = { ...DEFAULT_FORM_DATA, settings: {} }
  testResult.value = null
}

function seedDefaultsFromSchema(schema: ImportListSchema): void {
  const next: Record<string, unknown> = { ...formData.value.settings }
  for (const f of schema.settingsFields) {
    if (next[f.name] === undefined && f.defaultValue !== undefined) {
      next[f.name] = f.defaultValue
    }
  }
  formData.value.settings = next
}

function onSettingInput(field: ImportListSettingField, raw: string): void {
  let value: unknown = raw
  if (field.type === 'int') {
    value = raw === '' ? undefined : Number(raw)
    if (typeof value === 'number' && Number.isNaN(value)) value = undefined
  }
  formData.value.settings = { ...formData.value.settings, [field.name]: value }
}

async function loadFormDependencies(): Promise<void> {
  // Load in parallel -- don't block the modal on any one fetch.
  const [schemaRes, fpRes, qpRes, rfRes] = await Promise.allSettled([
    getImportListSchema(),
    getFilterProfiles(),
    getQualityProfiles(),
    apiService.getRootFolders(),
  ])

  if (schemaRes.status === 'fulfilled') schemas.value = schemaRes.value
  else errorTracking.captureException(schemaRes.reason as Error, { component: 'ImportListFormModal', operation: 'getImportListSchema' })

  if (fpRes.status === 'fulfilled') filterProfiles.value = fpRes.value
  else errorTracking.captureException(fpRes.reason as Error, { component: 'ImportListFormModal', operation: 'getFilterProfiles' })

  if (qpRes.status === 'fulfilled') qualityProfiles.value = qpRes.value
  else errorTracking.captureException(qpRes.reason as Error, { component: 'ImportListFormModal', operation: 'getQualityProfiles' })

  if (rfRes.status === 'fulfilled') rootFolders.value = rfRes.value
  else errorTracking.captureException(rfRes.reason as Error, { component: 'ImportListFormModal', operation: 'getRootFolders' })

  // If creating a new list, default provider to the first schema entry so the
  // per-provider settings section appears immediately.
  if (!props.editingImportList && !formData.value.providerType && schemas.value.length > 0) {
    formData.value.providerType = schemas.value[0].providerType
  }
  // Default filter profile to the first one available if none is chosen.
  if (!props.editingImportList && formData.value.filterProfileId === 0 && filterProfiles.value.length > 0) {
    formData.value.filterProfileId = filterProfiles.value[0].id
  }
  // Default quality profile to isDefault or first.
  if (!props.editingImportList && formData.value.qualityProfileId === 0 && qualityProfiles.value.length > 0) {
    const def = qualityProfiles.value.find((p) => p.isDefault)
    formData.value.qualityProfileId = (def?.id ?? qualityProfiles.value[0].id) ?? 0
  }
}

// When editing, copy into formData.
watch(
  () => props.editingImportList,
  (next) => {
    if (next) {
      formData.value = {
        name: next.name,
        providerType: next.providerType,
        isEnabled: next.isEnabled,
        shouldMonitor: next.shouldMonitor,
        qualityProfileId: next.qualityProfileId,
        filterProfileId: next.filterProfileId,
        rootFolderPath: next.rootFolderPath,
        syncIntervalHours: next.syncIntervalHours,
        settings: { ...next.settings },
      }
    } else {
      resetForm()
    }
    testResult.value = null
  },
  { immediate: true },
)

// Seed default setting values when the selected schema changes (add flow).
watch(selectedSchema, (schema) => {
  if (schema) seedDefaultsFromSchema(schema)
})

// Load dependencies only when the modal becomes visible -- saves an HTTP
// round-trip while it is hidden.
watch(
  () => props.visible,
  (v) => {
    if (v) {
      void loadFormDependencies()
    }
  },
  { immediate: false },
)

onMounted(() => {
  if (props.visible) void loadFormDependencies()
})

function closeModal(): void {
  resetForm()
  emit('close')
}

function buildPayload(): CreateImportListRequest {
  return {
    name: formData.value.name.trim(),
    providerType: formData.value.providerType,
    isEnabled: formData.value.isEnabled,
    shouldMonitor: formData.value.shouldMonitor,
    qualityProfileId: formData.value.qualityProfileId,
    filterProfileId: formData.value.filterProfileId,
    rootFolderPath: formData.value.rootFolderPath,
    syncIntervalHours: formData.value.syncIntervalHours,
    settings: { ...formData.value.settings },
  }
}

function validate(): string | null {
  const p = buildPayload()
  if (!p.name) return 'Name is required'
  if (!p.providerType) return 'Provider is required'
  if (!p.rootFolderPath) return 'Root folder is required'
  if (!p.qualityProfileId) return 'Quality profile is required'
  if (!p.filterProfileId) return 'Filter profile is required'
  if (!p.syncIntervalHours || p.syncIntervalHours < 1) return 'Sync interval must be at least 1 hour'
  // Provider-specific required fields
  const schema = selectedSchema.value
  if (schema) {
    for (const f of schema.settingsFields) {
      if (f.required) {
        const v = p.settings[f.name]
        if (v === undefined || v === null || v === '') return `${f.label} is required`
      }
    }
  }
  return null
}

async function handleTest(): Promise<void> {
  const err = validate()
  if (err) {
    toast.warning('Import list', err)
    return
  }
  testing.value = true
  testResult.value = null
  try {
    testResult.value = await testImportList(buildPayload())
    if (testResult.value.succeeded) {
      toast.success('Import list test', `Fetched ${testResult.value.sampleItems.length} sample item(s)`)
    } else {
      toast.error('Import list test failed', testResult.value.errorMessage || 'Unknown error')
    }
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListFormModal',
      operation: 'testImportList',
    })
    toast.error('Import list test failed', (error as Error).message || 'Unknown error')
  } finally {
    testing.value = false
  }
}

async function handleSubmit(): Promise<void> {
  const err = validate()
  if (err) {
    toast.warning('Import list', err)
    return
  }
  saving.value = true
  try {
    if (props.editingImportList) {
      await updateImportList(props.editingImportList.id, buildPayload())
      toast.success('Import list', 'Import list updated')
    } else {
      await createImportList(buildPayload())
      toast.success('Import list', 'Import list created')
    }
    emit('saved')
    closeModal()
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'ImportListFormModal',
      operation: 'saveImportList',
    })

    const described = describeApiError(error)
    switch (described.kind) {
      case 'validation': {
        const title = Object.keys(described.fieldErrors).length > 0
          ? 'Please fix the highlighted fields'
          : 'Invalid request'
        toast.error(title, described.message)
        break
      }
      case 'unauthorized':
        toast.error('Session expired', described.message)
        break
      case 'forbidden':
        toast.error('Permission denied', described.message)
        break
      default:
        toast.error('Save failed', described.message)
    }
  } finally {
    saving.value = false
  }
}
</script>

<style scoped>
.test-result {
  margin-top: 1rem;
  padding: 0.75rem 1rem;
  border-radius: 6px;
  border: 1px solid var(--border);
  background: var(--background-secondary);
}

.test-result.ok {
  border-color: rgba(76, 175, 80, 0.5);
  background: rgba(76, 175, 80, 0.08);
}

.test-result.bad {
  border-color: rgba(239, 68, 68, 0.5);
  background: rgba(239, 68, 68, 0.08);
}

.test-result-header {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  color: var(--text-primary);
}

.test-result-header svg {
  width: 18px;
  height: 18px;
  flex-shrink: 0;
}

.test-result.ok .test-result-header svg {
  color: #51cf66;
}

.test-result.bad .test-result-header svg {
  color: #ff6b6b;
}

.test-error {
  margin: 0.5rem 0 0 0;
  color: #ff6b6b;
  font-size: 0.9rem;
  white-space: pre-wrap;
}

.sample-list {
  margin: 0.5rem 0 0 0;
  padding-left: 1.25rem;
  color: var(--text-secondary);
  font-size: 0.9rem;
}

.sample-list li {
  margin: 0.15rem 0;
}

.sample-list .sample-title {
  color: var(--text-primary);
  font-weight: 500;
}

.sample-list .sample-author {
  margin-left: 0.25rem;
  color: var(--text-secondary);
}

.sample-list .more {
  color: var(--text-secondary);
  font-style: italic;
}
</style>
