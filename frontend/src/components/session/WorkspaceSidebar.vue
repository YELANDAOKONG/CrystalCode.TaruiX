<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArrowLeft, Folder, LockKeyhole, Plus, RefreshCw } from '@lucide/vue'
import { server } from '@/app/server'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'
import {
  AlertDialog, AlertDialogContent, AlertDialogHeader, AlertDialogTitle, AlertDialogDescription,
  AlertDialogFooter, AlertDialogCancel, AlertDialogAction,
} from '@/components/ui/alert-dialog'
import { t } from '@/i18n'
import SessionSearch from './SessionSearch.vue'
import SessionCategories from './SessionCategories.vue'
import type { SessionCategory } from '@/protocol/types'
import { useQuery } from '@/composables/query'

const emit = defineEmits<{ home: []; select: [] }>()
const model = server.model
const query = ref('')
const switching = ref(false)
const confirmClose = ref(false)
const workspace = computed(() => model.chrome?.workspace || server.workspace.value || '')
const folder = computed(() => workspace.value.split(/[\\/]/).filter(Boolean).at(-1) || workspace.value)
const ready = computed(() => model.loaded && server.phase.value === 'live' && model.server.state === 'ready')
const occupied = computed(() => model.turnActive || model.queue.length > 0 || model.interactions.length > 0)
const blocked = computed(() => !ready.value || occupied.value || switching.value || server.closing.value)
const { data, loading, failed, reload } = useQuery(async () => ready.value ? server.loadSessions(false) : [])

const category = ref<SessionCategory | 'any'>('any')
const matching = computed(() => {
  const term = query.value.toLocaleLowerCase().trim()
  return (data.value ?? []).filter(item =>
    !term || [item.topic, item.preview].some(value => value?.toLocaleLowerCase().includes(term)))
})

const items = computed(() => matching.value.filter(item => category.value === 'any' || item.category === category.value))

watch([ready, workspace, () => model.sessionId, () => model.turnActive], () => {
  if (ready.value && !model.turnActive) void reload()
})

async function switchTo(id?: string) {
  if (blocked.value) return
  switching.value = true
  try {
    const result = await server.send(id ? '/resume ' + id : '/clear')
    if (result?.accepted) {
      query.value = ''
      emit('select')
    }
  } finally {
    switching.value = false
  }
}

function home() {
  if (occupied.value) confirmClose.value = true
  else emit('home')
}
</script>

<template>
  <nav class="flex min-h-0 flex-1 flex-col gap-3 px-2 py-3 text-[13px]" :aria-label="t('desktop.sessions')">
    <Button variant="ghost" class="h-8 w-fit max-w-[90%] justify-start font-normal" :disabled="server.closing.value" @click="home">
      <ArrowLeft />{{ t('desktop.workspaces') }}
    </Button>
    <div class="flex items-center gap-2 px-2">
      <Folder class="text-muted-foreground size-4 shrink-0" />
      <span dir="auto" class="truncate font-semibold" :title="workspace">{{ folder }}</span>
    </div>
    <Button variant="outline" class="mx-1 justify-start" :disabled="blocked" @click="switchTo()">
      <Plus />{{ t('desktop.new') }}
    </Button>
    <div class="flex items-center gap-1">
      <SessionSearch v-model="query" />
      <Button size="icon-sm" variant="ghost" :aria-label="t('desktop.refresh')" :title="t('desktop.refresh')" :disabled="!ready || loading" @click="reload">
        <Spinner v-if="loading" />
        <RefreshCw v-else />
      </Button>
    </div>
    <SessionCategories v-model="category" :items="matching" compact />
    <div class="min-h-0 flex-1 overflow-y-auto overscroll-contain">
      <p v-if="failed" role="alert" class="text-destructive p-2">{{ t('desktop.historyError') }}</p>
      <p v-else-if="ready && !loading && !items.length" class="text-muted-foreground p-2">{{ query || category !== 'any' ? t('desktop.noResults') : t('catalog.sessions.empty') }}</p>
      <button v-for="item in items" :key="item.id" type="button"
        class="mb-0.5 flex w-full items-center gap-2 rounded-md px-2.5 py-2 text-left hover:bg-accent/60 disabled:opacity-60 aria-current:bg-accent aria-current:font-medium aria-current:opacity-100"
        :title="item.topic || item.preview || t('catalog.sessions.untitled')"
        :aria-current="item.id === model.sessionId ? 'page' : undefined" :disabled="blocked || item.open || item.id === model.sessionId"
        @click="switchTo(item.id)">
        <span class="min-w-0 flex-1 truncate">{{ item.topic || item.preview || t('catalog.sessions.untitled') }}</span>
        <LockKeyhole v-if="item.open && item.id !== model.sessionId" class="size-3 shrink-0" :aria-label="t('catalog.sessions.locked')" />
      </button>
    </div>
    <AlertDialog v-model:open="confirmClose">
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{{ t('desktop.close') }}</AlertDialogTitle>
          <AlertDialogDescription>{{ t('desktop.busyLocal') }}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{{ t('common.cancel') }}</AlertDialogCancel>
          <AlertDialogAction @click="emit('home')">{{ t('desktop.close') }}</AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  </nav>
</template>
