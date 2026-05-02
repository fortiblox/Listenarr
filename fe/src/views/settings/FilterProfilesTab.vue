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
    <div class="filter-profiles-tab">
      <div class="section-header">
        <h3>Filter Profiles</h3>
      </div>

      <FilterProfilesSection
        ref="sectionRef"
        :profiles="profiles"
        :loading="loading"
        :default-open="true"
        @refresh="load"
      />
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue'
import FilterProfilesSection from '@/views/settings/FilterProfilesSection.vue'
import type { FilterProfile } from '@/types'
import { getFilterProfiles } from '@/services/api'
import { useToast } from '@/services/toastService'
import { errorTracking } from '@/services/errorTracking'

const toast = useToast()
const profiles = ref<FilterProfile[]>([])
const loading = ref(false)
const sectionRef = ref<InstanceType<typeof FilterProfilesSection> | null>(null)

async function load(): Promise<void> {
  loading.value = true
  try {
    profiles.value = await getFilterProfiles()
  } catch (error) {
    errorTracking.captureException(error as Error, {
      component: 'FilterProfilesTab',
      operation: 'getFilterProfiles',
    })
    toast.error('Load failed', (error as Error).message || 'Failed to load filter profiles')
  } finally {
    loading.value = false
  }
}

function openAddFilterProfile(): void {
  sectionRef.value?.openAddProfile?.()
}

onMounted(() => {
  void load()
})

defineExpose({ openAddFilterProfile })
</script>

<style scoped>
.tab-content {
  animation: fadeIn 0.2s ease;
}

.filter-profiles-tab {
  width: 100%;
}

.section-header {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 1.5rem;
  padding-bottom: 1rem;
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}

.section-header h3 {
  margin: 0;
  color: #fff;
  font-size: 1.5rem;
  font-weight: 500;
}
</style>
