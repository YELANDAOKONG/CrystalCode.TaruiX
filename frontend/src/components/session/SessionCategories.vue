<script setup lang="ts">
import { computed } from 'vue'
import type { SessionCategory } from '@/protocol/types'
import { t } from '@/i18n'

const props = defineProps<{ items: { category: SessionCategory | null }[]; compact?: boolean }>()
const selected = defineModel<SessionCategory | 'any'>({ required: true })
const groups = ['any', 'interactive', 'automation', 'archived'] as const
const counts = computed(() => {
  const total = { any: props.items.length, interactive: 0, automation: 0, archived: 0 }
  for (const item of props.items) {
    if (item.category) total[item.category]++
  }
  return total
})
</script>

<template>
  <div role="group" :aria-label="t('catalog.sessions.categories')" class="shrink-0 gap-1"
    :class="compact ? 'grid grid-cols-2' : 'flex flex-wrap'">
    <button v-for="group in groups" :key="group" type="button" :aria-pressed="selected === group"
      class="text-muted-foreground hover:bg-accent/50 aria-pressed:bg-accent aria-pressed:text-accent-foreground flex items-center gap-1.5 min-h-8 rounded-md px-2.5 py-1.5 text-xs font-medium"
      :class="compact ? 'justify-between' : 'sm:text-[13px]'" @click="selected = group">
      {{ t(`catalog.sessions.${group}`) }}
      <span class="text-[11px] tabular-nums opacity-70">{{ counts[group] }}</span>
    </button>
  </div>
</template>
