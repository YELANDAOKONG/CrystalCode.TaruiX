<script setup lang="ts">
import { computed, ref } from 'vue'
import { SlidersHorizontal } from '@lucide/vue'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { processOptions } from '@/connection/desktop'
import { groups, flagName, lists, draftOptions, draftError, type LaunchKey } from '@/connection/launch'
import { t } from '@/i18n'
import type { SessionLaunchOptions } from '@/protocol/types'

defineProps<{ disabled: boolean }>()
const options = defineModel<SessionLaunchOptions>({ required: true })
const defaults = ref<SessionLaunchOptions>({})
const error = ref('')
const count = computed(() => Object.keys(options.value).length)
const open = ref(false)
const advanced = ref(false)
const query = ref('')
const draft = ref<Partial<Record<LaunchKey, string>>>({})
function label(key: LaunchKey) {
  const standard = groups.standard.find(field => field === key)
  return standard ? t(`launch.${standard}`) : flagName(key)
}
const visible = computed(() => {
  const term = advanced.value ? query.value.trim().toLowerCase() : ''
  return (Object.keys(groups) as (keyof typeof groups)[]).flatMap(name => {
    if (!advanced.value && name !== 'standard') return []
    const title = t(`launch.group.${name}`)
    const keys = groups[name].filter(key =>
      [title, label(key), key, flagName(key)].some(value => value.toLowerCase().includes(term)))
    return keys.length ? [{ title, keys }] : []
  })
})

processOptions().then(value => {
  defaults.value = { ...value, mode: value.plan ? 'plan' : value.work ? 'work' : value.mode }
}).catch(reason => { error.value = String(reason) })

function display(value: unknown) {
  return Array.isArray(value) ? value.join('\n') : String(value ?? '')
}
function toggle(show: boolean) {
  open.value = show
  if (!show) return
  query.value = ''
  fill(options.value)
}
function fill(values: SessionLaunchOptions) {
  draft.value = Object.fromEntries(Object.values(groups).flat().map(key => [key, display(values[key])]))
}
const invalid = computed(() => draftError(draft.value))
function apply() {
  if (invalid.value) return
  options.value = draftOptions(draft.value)
  open.value = false
}
</script>

<template>
  <div>
    <Dialog :open="open" @update:open="toggle">
      <DialogTrigger as-child>
        <Button variant="outline" :disabled="disabled" :title="t('launch.title')" :aria-label="t('launch.title')">
          <SlidersHorizontal />
          <span class="hidden lg:inline">{{ t('launch.title') }}</span>
          <span v-if="count || error" class="text-primary">{{ error ? '!' : count }}</span>
        </Button>
      </DialogTrigger>
      <DialogContent class="flex max-h-[85dvh] flex-col sm:max-w-xl">
        <DialogHeader>
          <DialogTitle>{{ t('launch.title') }}</DialogTitle>
          <DialogDescription>{{ t('launch.hint') }}</DialogDescription>
        </DialogHeader>
        <div class="flex items-center gap-3">
          <div class="flex shrink-0 rounded-lg bg-muted p-1">
            <Button v-for="tab in [false, true]" :key="String(tab)" class="h-7 text-xs"
              :aria-pressed="advanced === tab" :variant="advanced === tab ? 'outline' : 'ghost'"
              @click="advanced = tab">{{ t(tab ? 'launch.advanced' : 'launch.standard') }}</Button>
          </div>
          <Input v-if="advanced" v-model="query" type="search" autocomplete="off" :placeholder="t('launch.search')" :aria-label="t('launch.search')" />
        </div>
        <p v-if="error" role="alert" class="text-sm text-destructive">{{ error }}</p>
        <div :key="String(advanced) + query" class="min-h-0 space-y-5 overflow-y-auto px-1 py-1">
          <p v-if="!visible.length" class="text-sm text-muted-foreground">{{ t('launch.empty') }}</p>
          <section v-for="group in visible" :key="group.title">
            <h3 v-if="advanced" class="mb-3 border-b pb-2 text-sm font-semibold">{{ group.title }}</h3>
            <div class="grid gap-3" :class="{ 'sm:grid-cols-2': advanced }">
              <label v-for="key in group.keys" :key="key" class="grid min-w-0 content-start gap-1.5 text-xs" :title="flagName(key)">
                <span class="break-all">{{ label(key) }}</span>
                <textarea autocomplete="off" autocorrect="off" autocapitalize="off" :spellcheck="false" v-if="lists.has(key)" v-model="draft[key]" rows="3" class="rounded-md border bg-field p-2 text-sm"
                  :placeholder="display(defaults[key]) || t('launch.lines')" />
                <Input v-else :model-value="draft[key] ?? ''" :placeholder="display(defaults[key]) || t('launch.inherit')"
                  :aria-invalid="invalid?.key === key" autocorrect="off" autocapitalize="off" :spellcheck="false" autocomplete="off"
                  @update:model-value="draft[key] = String($event)" />
              </label>
            </div>
          </section>
        </div>
        <p v-if="invalid" role="alert" class="text-xs text-destructive">{{ label(invalid.key) }} · {{ invalid.expected }}</p>
        <div class="flex justify-between border-t pt-3">
          <Button variant="ghost" @click="fill({})">{{ t('launch.clear') }}</Button>
          <Button :disabled="!!invalid" @click="apply">{{ t('launch.apply') }}</Button>
        </div>
      </DialogContent>
    </Dialog>
  </div>
</template>
