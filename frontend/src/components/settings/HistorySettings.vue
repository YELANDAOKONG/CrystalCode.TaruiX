<script setup lang="ts">
import { pageSizes, projectPageSize, sessionPageSize } from '@/composables/history'
import { t } from '@/i18n'
import ChoiceSelect from './ChoiceSelect.vue'

const options = pageSizes.map(size => ({ label: String(size), value: String(size), help: '' }))
</script>

<template>
  <section class="space-y-3 text-sm">
    <h3 class="font-medium">{{ t('desktop.listSettings') }}</h3>
    <p class="text-muted-foreground text-xs">{{ t('desktop.pageHint') }}</p>
    <div class="grid grid-cols-[1fr_6rem] items-center gap-3">
      <label for="project-count">{{ t('desktop.projects') }}</label>
      <ChoiceSelect id="project-count" :options="options" :model-value="String(projectPageSize)" @change="projectPageSize = Number($event)" />
      <label for="session-count">{{ t('desktop.sessions') }}</label>
      <ChoiceSelect id="session-count" :options="options" :model-value="String(sessionPageSize)" @change="sessionPageSize = Number($event)" />
    </div>
  </section>
</template>
