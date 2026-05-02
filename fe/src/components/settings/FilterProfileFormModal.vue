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
        :title="editingProfile ? 'Edit Filter Profile' : 'Add Filter Profile'"
        :icon="PhFunnel"
        iconLabel="Filter Profile"
        @close="closeModal"
      />
    </template>

    <template #default>
      <ModalForm :submitting="saving" @submit="handleSubmit">
        <ModalBody>
          <FormSection title="Name" :icon="PhTag">
            <FormRow label="Name *" labelFor="fp-name">
              <input
                id="fp-name"
                v-model="formData.name"
                type="text"
                required
                placeholder="e.g., Unabridged English Only"
                autocomplete="off"
              />
            </FormRow>
          </FormSection>

          <!-- Pre-resolve filters -->
          <div class="collapsible">
            <button
              type="button"
              class="collapsible-header"
              :aria-expanded="open.preResolve"
              @click="toggle('preResolve')"
            >
              <PhCaretRight :class="['collapse-caret', { open: open.preResolve }]" />
              <span class="collapsible-title">Pre-resolve filters</span>
              <span class="collapsible-hint">Cheap, applied before any API call</span>
            </button>
            <div v-if="open.preResolve" class="collapsible-body">
              <CheckboxCard
                v-model="formData.skipPartsAndSets"
                title="Skip parts and sets"
                description="Skip titles that look like box sets, omnibuses, or numbered series entries (matches Readarr)."
              />
              <FormRow
                label="Title exclude patterns"
                labelFor="fp-title-excl"
                help="Regular expressions (one per line). Items whose title matches any pattern are skipped."
              >
                <textarea
                  id="fp-title-excl"
                  :value="joinLines(formData.titleExcludePatterns)"
                  @input="formData.titleExcludePatterns = splitLines(($event.target as HTMLTextAreaElement).value)"
                  rows="3"
                  placeholder="^kids?\\s&#10;bonus\\s+edition"
                />
              </FormRow>
              <FormRow
                label="Author exclude patterns"
                labelFor="fp-author-excl"
                help="Regular expressions (one per line). Items whose author matches any pattern are skipped."
              >
                <textarea
                  id="fp-author-excl"
                  :value="joinLines(formData.authorExcludePatterns)"
                  @input="formData.authorExcludePatterns = splitLines(($event.target as HTMLTextAreaElement).value)"
                  rows="3"
                  placeholder="James Patterson"
                />
              </FormRow>
            </div>
          </div>

          <!-- Post-resolve cheap -->
          <div class="collapsible">
            <button
              type="button"
              class="collapsible-header"
              :aria-expanded="open.postResolve"
              @click="toggle('postResolve')"
            >
              <PhCaretRight :class="['collapse-caret', { open: open.postResolve }]" />
              <span class="collapsible-title">Post-resolve filters</span>
              <span class="collapsible-hint">Cheap, ResolveResult metadata only</span>
            </button>
            <div v-if="open.postResolve" class="collapsible-body">
              <CheckboxCard
                v-model="formData.requireAudibleAsin"
                title="Require Audible ASIN"
                description="Skip items that fail to resolve to an Audible ASIN. Recommended."
              />
            </div>
          </div>

          <!-- Deep filters -->
          <div class="collapsible">
            <button
              type="button"
              class="collapsible-header"
              :aria-expanded="open.deep"
              @click="toggle('deep')"
            >
              <PhCaretRight :class="['collapse-caret', { open: open.deep }]" />
              <span class="collapsible-title">Deep filters</span>
              <span class="collapsible-hint">Requires Audible metadata lookup (one extra call per item)</span>
            </button>
            <div v-if="open.deep" class="collapsible-body">
              <CheckboxCard
                v-model="formData.deepFilterEnabled"
                title="Enable deep filters"
                description="Without this, the filters in this section are ignored."
              />
              <CheckboxCard
                v-model="formData.allowAbridged"
                title="Allow abridged editions"
                description="When off, abridged Audible editions are skipped."
              />

              <div class="form-row">
                <FormRow label="Min runtime (hours)" labelFor="fp-min-runtime" help="0 = no minimum">
                  <input
                    id="fp-min-runtime"
                    v-model.number="formData.minRuntimeHours"
                    type="number"
                    min="0"
                    step="0.5"
                  />
                </FormRow>
                <FormRow label="Max runtime (hours)" labelFor="fp-max-runtime" help="0 = no maximum">
                  <input
                    id="fp-max-runtime"
                    v-model.number="formData.maxRuntimeHours"
                    type="number"
                    min="0"
                    step="0.5"
                  />
                </FormRow>
              </div>

              <div class="form-row">
                <FormRow label="Min publication year" labelFor="fp-min-year" help="0 = no minimum">
                  <input
                    id="fp-min-year"
                    v-model.number="formData.minPublicationYear"
                    type="number"
                    min="0"
                    max="2100"
                  />
                </FormRow>
                <FormRow label="Max publication year" labelFor="fp-max-year" help="0 = no maximum">
                  <input
                    id="fp-max-year"
                    v-model.number="formData.maxPublicationYear"
                    type="number"
                    min="0"
                    max="2100"
                  />
                </FormRow>
              </div>

              <FormRow
                label="Allowed languages"
                labelFor="fp-langs"
                help="Comma-separated. Empty = any. Matched case-insensitively with prefix match (e.g. 'en' matches 'english')."
              >
                <input
                  id="fp-langs"
                  :value="joinCsv(formData.allowedLanguages)"
                  @input="formData.allowedLanguages = splitCsv(($event.target as HTMLInputElement).value)"
                  type="text"
                  placeholder="english, spanish"
                />
              </FormRow>

              <FormRow
                label="Excluded publishers"
                labelFor="fp-publishers"
                help="Comma-separated. Items with any of these publishers are skipped."
              >
                <input
                  id="fp-publishers"
                  :value="joinCsv(formData.excludedPublishers)"
                  @input="formData.excludedPublishers = splitCsv(($event.target as HTMLInputElement).value)"
                  type="text"
                  placeholder="Audible Studios, Podium Audio"
                />
              </FormRow>

              <FormRow
                label="Excluded narrators"
                labelFor="fp-narrators"
                help="Comma-separated. Items with any of these narrators are skipped."
              >
                <input
                  id="fp-narrators"
                  :value="joinCsv(formData.excludedNarrators)"
                  @input="formData.excludedNarrators = splitCsv(($event.target as HTMLInputElement).value)"
                  type="text"
                  placeholder="Ray Porter"
                />
              </FormRow>

              <FormRow
                label="Excluded genres"
                labelFor="fp-genres-excl"
                help="Comma-separated. Items tagged with any of these genres are skipped."
              >
                <input
                  id="fp-genres-excl"
                  :value="joinCsv(formData.excludedGenres)"
                  @input="formData.excludedGenres = splitCsv(($event.target as HTMLInputElement).value)"
                  type="text"
                  placeholder="Romance, Erotica"
                />
              </FormRow>

              <FormRow
                label="Included genres"
                labelFor="fp-genres-incl"
                help="Comma-separated. When set, items must have at least one of these genres."
              >
                <input
                  id="fp-genres-incl"
                  :value="joinCsv(formData.includedGenres)"
                  @input="formData.includedGenres = splitCsv(($event.target as HTMLInputElement).value)"
                  type="text"
                  placeholder="Science Fiction, Fantasy"
                />
              </FormRow>

              <FormRow
                label="Min Audible rating"
                labelFor="fp-min-rating"
                help="0 = no minimum. Typical Audible scale is 0-5."
              >
                <input
                  id="fp-min-rating"
                  v-model.number="formData.minAudibleRating"
                  type="number"
                  min="0"
                  max="5"
                  step="0.1"
                />
              </FormRow>

              <FormRow
                label="Min rating sample size"
                labelFor="fp-min-num-ratings"
                help="Minimum number of Audible ratings required before the rating filter kicks in. Guards against a 5.0-average on 3 reviews. 0 = no minimum."
              >
                <input
                  id="fp-min-num-ratings"
                  v-model.number="formData.minAudibleNumRatings"
                  type="number"
                  min="0"
                  step="1"
                />
              </FormRow>
            </div>
          </div>

          <!-- Throttling -->
          <div class="collapsible">
            <button
              type="button"
              class="collapsible-header"
              :aria-expanded="open.throttle"
              @click="toggle('throttle')"
            >
              <PhCaretRight :class="['collapse-caret', { open: open.throttle }]" />
              <span class="collapsible-title">Throttling</span>
              <span class="collapsible-hint">Limits applied once per sync run</span>
            </button>
            <div v-if="open.throttle" class="collapsible-body">
              <FormRow
                label="Max books per sync"
                labelFor="fp-max-books"
                help="0 = unlimited. Safety cap to avoid flooding the library on a huge list."
              >
                <input
                  id="fp-max-books"
                  v-model.number="formData.maxBooksPerSync"
                  type="number"
                  min="0"
                />
              </FormRow>
            </div>
          </div>
        </ModalBody>
      </ModalForm>
    </template>

    <template #footer>
      <ModalFooter
        :showCancel="true"
        :showSave="true"
        :saving="saving"
        @cancel="closeModal"
        @save="handleSubmit"
      />
    </template>
  </Modal>
</template>

<script setup lang="ts">
import { ref, reactive, watch } from 'vue'
import { Modal, ModalHeader, ModalFooter, ModalBody, ModalForm } from '@/components/feedback'
import FormSection from '@/components/settings/FormSection.vue'
import FormRow from '@/components/settings/FormRow.vue'
import CheckboxCard from '@/components/settings/CheckboxCard.vue'
import { PhFunnel, PhTag, PhCaretRight } from '@phosphor-icons/vue'
import type { FilterProfile, CreateFilterProfileRequest } from '@/types'
import { createFilterProfile, updateFilterProfile } from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'
import { describeApiError } from '@/utils/apiErrors'

interface Props {
  visible: boolean
  editingProfile: FilterProfile | null
}

interface Emits {
  (e: 'close'): void
  (e: 'saved'): void
}

const props = defineProps<Props>()
const emit = defineEmits<Emits>()
const toast = useToast()

const saving = ref(false)

const open = reactive({
  preResolve: true,
  postResolve: true,
  deep: false,
  throttle: false,
})

function toggle(key: keyof typeof open): void {
  open[key] = !open[key]
}

const DEFAULT_FORM: CreateFilterProfileRequest = {
  name: '',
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
  minAudibleNumRatings: 0,
  maxBooksPerSync: 0,
}

const formData = ref<CreateFilterProfileRequest>({ ...DEFAULT_FORM })

watch(
  () => props.editingProfile,
  (next) => {
    if (next) {
      formData.value = {
        name: next.name,
        skipPartsAndSets: next.skipPartsAndSets,
        titleExcludePatterns: [...(next.titleExcludePatterns ?? [])],
        authorExcludePatterns: [...(next.authorExcludePatterns ?? [])],
        requireAudibleAsin: next.requireAudibleAsin,
        deepFilterEnabled: next.deepFilterEnabled,
        allowAbridged: next.allowAbridged,
        minRuntimeHours: next.minRuntimeHours,
        maxRuntimeHours: next.maxRuntimeHours,
        minPublicationYear: next.minPublicationYear,
        maxPublicationYear: next.maxPublicationYear,
        allowedLanguages: [...(next.allowedLanguages ?? [])],
        excludedPublishers: [...(next.excludedPublishers ?? [])],
        excludedNarrators: [...(next.excludedNarrators ?? [])],
        excludedGenres: [...(next.excludedGenres ?? [])],
        includedGenres: [...(next.includedGenres ?? [])],
        minAudibleRating: next.minAudibleRating,
        minAudibleNumRatings: next.minAudibleNumRatings ?? 0,
        maxBooksPerSync: next.maxBooksPerSync,
      }
    } else {
      formData.value = { ...DEFAULT_FORM }
    }
  },
  { immediate: true },
)

function joinLines(list: string[]): string {
  return (list ?? []).join('\n')
}

function splitLines(v: string): string[] {
  return v
    .split(/\r?\n/)
    .map((s) => s.trim())
    .filter((s) => s.length > 0)
}

function joinCsv(list: string[]): string {
  return (list ?? []).join(', ')
}

function splitCsv(v: string): string[] {
  return v
    .split(',')
    .map((s) => s.trim())
    .filter((s) => s.length > 0)
}

function closeModal(): void {
  formData.value = { ...DEFAULT_FORM }
  emit('close')
}

async function handleSubmit(): Promise<void> {
  if (!formData.value.name.trim()) {
    toast.warning('Filter profile', 'Name is required')
    return
  }
  saving.value = true
  try {
    if (props.editingProfile) {
      await updateFilterProfile(props.editingProfile.id, { ...formData.value })
      toast.success('Filter profile', 'Filter profile updated')
    } else {
      await createFilterProfile({ ...formData.value })
      toast.success('Filter profile', 'Filter profile created')
    }
    emit('saved')
    closeModal()
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'FilterProfileFormModal',
      operation: 'saveFilterProfile',
    })

    // Route errors by category: validation shows per-field issues, auth prompts re-sign-in,
    // everything else falls through to the generic save-failed toast.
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
.collapsible {
  margin-bottom: 1rem;
  border: 1px solid var(--border, #333);
  border-radius: 6px;
  background: var(--background-secondary, #222);
}

.collapsible-header {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  width: 100%;
  padding: 0.75rem 1rem;
  background: transparent;
  border: 0;
  color: var(--text-primary, #fff);
  font-size: 1rem;
  font-weight: 500;
  cursor: pointer;
  text-align: left;
}

.collapsible-header:hover {
  background: rgba(255, 255, 255, 0.04);
}

.collapse-caret {
  width: 16px;
  height: 16px;
  transition: transform 0.15s;
}

.collapse-caret.open {
  transform: rotate(90deg);
}

.collapsible-title {
  flex: 0 0 auto;
}

.collapsible-hint {
  margin-left: auto;
  color: var(--text-secondary, #adb5bd);
  font-size: 0.85rem;
  font-weight: 400;
}

.collapsible-body {
  padding: 0.5rem 1rem 1rem 1rem;
  border-top: 1px solid var(--border, #333);
}

.form-row {
  display: flex;
  gap: 1rem;
}

@media (max-width: 768px) {
  .form-row {
    flex-direction: column;
  }

  .collapsible-hint {
    display: none;
  }
}
</style>
