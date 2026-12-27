<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ArrowLeft, Folder, LockKeyhole, Plus, RefreshCw } from '@lucide/vue'
import { useSessionNavigation } from '@/composables/session-navigation'
import { server } from '@/app/server'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'
import { useHistory } from '@/composables/history'
import { t } from '@/i18n'
import SessionSearch from './SessionSearch.vue'
import SessionCategories from './SessionCategories.vue'

const emit = defineEmits<{ home: []; select: [] }>()
const model = server.model
const switching = ref(false)
const workspace = computed(() => model.chrome?.workspace || server.workspace.value || '')
const folder = computed(() => workspace.value.split(/[\\/]/).filter(Boolean).at(-1) || workspace.value)
const ready = computed(() => model.loaded && server.phase.value === 'live' && model.server.state === 'ready')
const blocked = computed(() => !ready.value || model.activity === 'compacting' || switching.value || server.closing.value)
const { history, loading, filter: query, counts, category, total, refresh, loadPage } = useHistory(workspace, true)

watch([ready, () => model.sessionId, () => model.turnActive], () => {
  if (ready.value && !model.turnActive) void refresh()
})

async function switchTo(id?: string) {
  if (blocked.value || (id && history.value.find(item => item.id === id)?.locked)) return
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

const navigation = useSessionNavigation()
</script>

<template>
  <nav class="flex min-h-0 flex-1 flex-col gap-3 px-2 py-3 text-[13px]" :aria-label="t('desktop.sessions')">
    <Button variant="ghost" class="h-8 w-fit max-w-[90%] justify-start font-normal" :disabled="server.closing.value" @click="navigation.request('close', () => emit('home'))">
      <ArrowLeft />{{ t('desktop.workspaces') }}
    </Button>
    <div class="flex items-center gap-2 px-2">
      <Folder class="text-muted-foreground size-4 shrink-0" />
      <span dir="auto" class="truncate font-semibold" :title="workspace">{{ folder }}</span>
    </div>
    <Button variant="outline" class="mx-1 justify-start" :disabled="blocked" @click="navigation.request('new', () => switchTo())">
      <Plus />{{ t('desktop.new') }}
    </Button>
    <div class="flex items-center gap-1">
      <SessionSearch v-model="query" />
      <Button size="icon-sm" variant="ghost" :aria-label="t('desktop.refresh')" :title="t('desktop.refresh')" :disabled="!ready || loading" @click="refresh">
        <Spinner v-if="loading" />
        <RefreshCw v-else />
      </Button>
    </div>
    <SessionCategories v-model="category" :counts="counts" compact />
    <div ref="list" class="min-h-0 flex-1 overflow-y-auto overscroll-contain">
      <p v-if="ready && !loading && !history.length" class="text-muted-foreground p-2">{{ query || category !== 'any' ? t('desktop.noResults') : t('catalog.sessions.empty') }}</p>
      <button v-for="item in history" :key="item.id" type="button"
        class="mb-0.5 flex w-full items-center gap-2 rounded-md px-2.5 py-2 text-left hover:bg-accent/60 disabled:opacity-60 aria-current:bg-accent aria-current:font-medium aria-current:opacity-100"
        :title="item.locked && item.id !== model.sessionId ? t('catalog.sessions.open') : item.title || t('catalog.sessions.untitled')"
        :aria-current="item.id === model.sessionId ? 'page' : undefined" :disabled="blocked || item.locked || item.id === model.sessionId"
        @click="navigation.request('switch', () => switchTo(item.id))">
        <span class="min-w-0 flex-1 truncate">{{ item.title || t('catalog.sessions.untitled') }}</span>
        <LockKeyhole v-if="item.locked && item.id !== model.sessionId" class="size-3.5 shrink-0" :aria-label="t('catalog.sessions.locked')" />
      </button>
      <Button v-if="history.length < total" :disabled="loading" class="w-full text-xs" variant="ghost" @click="loadPage(history.length)">
        {{ t('desktop.moreSessions', { count: total - history.length }) }}
      </Button>
    </div>
  </nav>
</template>
