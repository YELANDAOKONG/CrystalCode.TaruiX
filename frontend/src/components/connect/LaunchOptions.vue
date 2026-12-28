<script setup lang="ts">
import { computed, ref } from 'vue'
import { SlidersHorizontal } from '@lucide/vue'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover'
import { processOptions } from '@/connection/desktop'
import { t } from '@/i18n'
import type { SessionLaunchOptions } from '@/protocol/types'

defineProps<{ disabled: boolean }>()
const options = defineModel<SessionLaunchOptions>({ required: true })
const fields = ['provider', 'model', 'thinking', 'approval', 'mode'] as const
const defaults = ref<SessionLaunchOptions>({})
const error = ref('')
const count = computed(() => Object.keys(options.value).length)

processOptions().then(value => {
  defaults.value = { ...value, mode: value.plan ? 'plan' : value.work ? 'work' : value.mode }
}).catch(reason => { error.value = String(reason) })

function update(key: typeof fields[number], value: string | number) {
  const next = { ...options.value }
  if (String(value).trim()) next[key] = String(value).trim()
  else delete next[key]
  options.value = next
}
</script>

<template>
  <div>
    <Popover>
      <PopoverTrigger as-child>
        <Button variant="outline" :disabled="disabled" :title="t('launch.title')" :aria-label="t('launch.title')">
          <SlidersHorizontal />
          <span class="hidden lg:inline">{{ t('launch.title') }}</span>
          <span v-if="count || error" class="text-primary">{{ error ? '!' : count }}</span>
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" class="max-h-[75vh] w-80 space-y-3 overflow-y-auto">
        <div class="flex items-center justify-between">
          <strong class="text-sm">{{ t('launch.title') }}</strong>
          <Button variant="ghost" class="h-7 text-xs" :disabled="!count" @click="options = {}">{{ t('launch.clear') }}</Button>
        </div>
        <p class="text-xs text-muted-foreground">{{ t('launch.hint') }}</p>
        <p v-if="error" role="alert" class="text-sm text-destructive">{{ error }}</p>
        <label v-for="key in fields" :key="key" class="grid gap-1 text-xs">
          {{ t(`launch.${key}`) }}
          <Input :model-value="options[key] ?? ''" :placeholder="defaults[key] ?? t('launch.inherit')"
            :spellcheck="false" autocomplete="off" @update:model-value="update(key, $event)" />
        </label>
      </PopoverContent>
    </Popover>
  </div>
</template>
