<script setup lang="ts">
import { computed } from 'vue'
import { TriangleAlert } from '@lucide/vue'
import { loadAll, projectPageSize, projectSizes, sessionPageSize, sessionSizes } from '@/composables/history'
import { t } from '@/i18n'
import ChoiceSelect from './ChoiceSelect.vue'
import SettingsGroup from './SettingsGroup.vue'

const options = (sizes: number[]) => computed(() => sizes.map(size => ({
  label: size === loadAll ? t('desktop.loadAll') : String(size),
  value: String(size),
  help: '',
})))
const projectOptions = options(projectSizes)
const sessionOptions = options(sessionSizes)
</script>

<template>
  <SettingsGroup :title="t('desktop.listSettings')" :help="t('desktop.pageHint')" scope="browser">
    <div class="grid grid-cols-[1fr_8rem] items-center gap-3 py-3 text-sm">
      <label for="project-count">{{ t('desktop.projects') }}</label>
      <ChoiceSelect id="project-count" :options="projectOptions" :model-value="String(projectPageSize)" @change="projectPageSize = Number($event)" />
      <label for="session-count">{{ t('desktop.sessions') }}</label>
      <ChoiceSelect id="session-count" :options="sessionOptions" :model-value="String(sessionPageSize)" @change="sessionPageSize = Number($event)" />
    </div>
    <p v-if="projectPageSize === loadAll || sessionPageSize === loadAll" role="status"
      class="flex items-start gap-2 py-3 text-xs leading-5 text-amber-800 dark:text-amber-300">
      <TriangleAlert class="mt-0.5 size-4 shrink-0" aria-hidden="true" />
      {{ t('desktop.loadAllWarning') }}
    </p>
  </SettingsGroup>
</template>