<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { invoke } from '@tauri-apps/api/core'
import { ChevronDown, Ellipsis, Folder, FolderOpen, FolderPlus, Globe, Layers, LockKeyhole, Plus, Search, X } from '@lucide/vue'
import LanguageMenu from '@/components/common/LanguageMenu.vue'
import LogoMark from '@/components/common/LogoMark.vue'
import ThemeMenu from '@/components/common/ThemeMenu.vue'
import { Button } from '@/components/ui/button'
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger } from '@/components/ui/dropdown-menu'
import { Spinner } from '@/components/ui/spinner'
import { callBridge } from '@/connection/desktop'
import { server } from '@/app/server'
import { t } from '@/i18n'

const picking = ref(false)
const { recent, closing } = server
const busy = computed(() => server.phase.value === 'connecting' || closing.value || picking.value)

async function chooseFolder() {
  picking.value = true
  try {
    const path = await invoke<string | null>('choose_workspace')
    if (path) await server.openWorkspace(path)
  } catch (error) {
    server.showDesktopError('picker', error, chooseFolder)
  } finally {
    picking.value = false
  }
}

function folderName(path: string) {
  return path.split(/[\\/]/).filter(Boolean).at(-1) || path
}
interface HistoryItem {
  workspace: string
  id: string
  title: string
  updatedUtc: string | null
  locked: boolean
}

const history = ref<HistoryItem[]>([])
const filter = ref('')
const project = ref('')
const loading = ref(true)

const sessions = computed(() => {
  const query = filter.value.trim().toLocaleLowerCase()
  return history.value.filter(item => (project.value ? project.value === item.workspace : recent.value.includes(item.workspace))
    && (!query || [item.title, item.workspace].some(field => field.toLocaleLowerCase().includes(query))))
})

function selectProject(path: string) {
  project.value = path
  filter.value = ''
}

function forget(path: string) {
  if (path === project.value) selectProject('')
  server.forgetWorkspace(path)
}

async function refresh() {
  loading.value = true
  try {
    const items = await callBridge<HistoryItem[]>('crystal.history', {}, AbortSignal.timeout(15000))
    history.value = items
    server.seedRecent(items.map(item => item.workspace))
  } catch (error) {
    if (!server.desktopError.value) server.showDesktopError('history', error, refresh)
  } finally {
    loading.value = false
  }
}

function date(iso: string | null) {
  return iso ? new Date(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric' }) : ''
}

onMounted(refresh)
</script>

<template>
  <div class="workspace-page flex h-dvh flex-col overflow-auto">
    <header class="flex items-center gap-1 px-5 py-3">
      <LogoMark v-if="recent.length" class="mr-1 size-5!" />
      <span v-if="recent.length" class="mr-auto text-sm font-semibold">{{ t('app.name') }}</span>
      <div v-else class="mr-auto" />
      <LanguageMenu />
      <ThemeMenu />
      <DropdownMenu>
        <DropdownMenuTrigger as-child>
          <Button variant="ghost" size="icon" :disabled="busy" :aria-label="t('common.more')" :title="t('common.more')">
            <Ellipsis />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end">
          <DropdownMenuItem @select="server.toggleRemote(true)">
            <Globe />{{ t('desktop.connect') }}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>
    </header>

    <main class="mx-auto w-full px-6" :class="recent.length ? 'mt-[clamp(1rem,9vh,6rem)] max-w-[66rem] pb-10' : 'my-auto max-w-lg pb-[12vh]'">
      <div v-if="!recent.length" class="flex flex-col items-center text-center">
        <div class="mark relative mb-5 grid size-24 place-items-center" aria-hidden="true">
          <LogoMark crystal class="size-20!" />
        </div>
        <h1 class="text-[2.55rem] leading-tight font-semibold tracking-[-.045em]">{{ t('app.name') }}</h1>
        <p class="text-muted-foreground mt-2 text-sm leading-6">{{ t('desktop.lead') }}</p>
        <Button class="mt-7 h-11 w-full max-w-[16rem] text-[15px]" :disabled="busy" @click="chooseFolder">
          <Spinner v-if="busy" />
          <FolderOpen v-else class="size-[18px]" />
          {{ server.phase.value === 'connecting' ? t('desktop.opening') : t('desktop.open') }}
        </Button>
      </div>
      <div v-else class="grid min-w-0 grid-cols-1 gap-8 lg:grid-cols-[16rem_minmax(0,1fr)]">
        <aside class="hidden min-w-0 lg:block">
          <div class="text-muted-foreground mb-3 flex h-9 items-center justify-between pl-2 text-[13px] font-medium">
            <h2>{{ t('desktop.projects') }}</h2>
            <Button variant="ghost" size="icon-sm" :title="t('desktop.open')" :aria-label="t('desktop.open')" :disabled="busy" @click="chooseFolder">
              <FolderPlus />
            </Button>
          </div>
          <Button variant="ghost" class="mb-1 w-full justify-start" :class="{ 'bg-accent': !project }" @click="selectProject('')">
            <Layers />{{ t('desktop.all') }}
          </Button>
          <div v-for="path in recent" :key="path" class="group mb-1 flex items-center gap-1 rounded-md hover:bg-accent/60" :class="{ 'bg-accent': project === path }">
            <button class="flex min-w-0 flex-1 items-center gap-2.5 rounded-md px-3 py-2 text-left text-sm" :aria-pressed="project === path" :title="path" @click="selectProject(path)">
              <Folder class="text-muted-foreground size-4 shrink-0" />
              <span class="truncate">{{ folderName(path) }}</span>
            </button>
            <Button variant="ghost" size="icon-sm" class="shrink-0 opacity-60 group-hover:opacity-100 focus-visible:opacity-100 pointer-fine:opacity-0"
              :title="t('desktop.forget')" :aria-label="t('desktop.forget') + ' · ' + folderName(path)" :disabled="busy" @click="forget(path)">
              <X />
            </Button>
          </div>
        </aside>

        <div class="min-w-0">
          <div class="mb-4 flex items-center justify-between gap-3">
            <h1 class="truncate text-xl font-semibold tracking-tight" :title="project">{{ project ? folderName(project) : t('desktop.sessions') }}</h1>
            <Button :disabled="busy" @click="project ? server.openWorkspace(project) : chooseFolder()">
              <Spinner v-if="busy" />
              <Plus v-else-if="project" />
              <FolderOpen v-else />
              {{ project ? t('desktop.new') : t('desktop.open') }}
            </Button>
          </div>
          <div class="flex gap-2">
            <DropdownMenu>
              <DropdownMenuTrigger as-child>
                <Button variant="outline" class="max-w-[42%] lg:hidden"><Folder /><span class="truncate">{{ project ? folderName(project) : t('desktop.all') }}</span><ChevronDown /></Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="start">
                <DropdownMenuItem @select="selectProject('')"><Layers />{{ t('desktop.all') }}</DropdownMenuItem>
                <DropdownMenuItem v-for="path in recent" :key="path" :title="path" @select="selectProject(path)">
                  <Folder />{{ folderName(path) }}
                </DropdownMenuItem>
                <DropdownMenuItem :disabled="busy" @select="chooseFolder"><FolderPlus />{{ t('desktop.open') }}</DropdownMenuItem>
                <DropdownMenuItem v-if="project" @select="forget(project)"><X />{{ t('desktop.forget') }}</DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
            <label class="bg-field focus-within:ring-ring/50 flex h-9 min-w-0 flex-1 items-center gap-2 rounded-md border px-3 focus-within:ring-2">
              <Search class="text-muted-foreground size-4 shrink-0" />
              <input v-model="filter" type="search" class="min-w-0 flex-1 bg-transparent text-sm outline-none" :placeholder="t('desktop.filter')" :aria-label="t('desktop.filter')" />
            </label>
          </div>

          <p v-if="!sessions.length && filter" class="text-muted-foreground py-12 text-center text-sm">{{ t('desktop.noResults') }}</p>
          <template v-else>
            <section v-for="path in project ? [project] : recent" :key="path" class="mt-6">
              <div v-if="!filter || sessions.some(item => item.workspace === path)" class="mb-1 flex items-center gap-2 px-2 text-[13px]">
                <FolderOpen class="text-muted-foreground size-4 shrink-0" />
                <h2 v-if="!project" class="max-w-[48%] truncate font-medium">{{ folderName(path) }}</h2>
                <span dir="ltr" class="text-muted-foreground min-w-0 flex-1 truncate text-xs" :title="path">{{ path }}</span>
                <Button v-if="!project" variant="ghost" class="h-7 text-xs" :disabled="busy" @click="server.openWorkspace(path)">
                  <Plus />{{ t('desktop.new') }}
                </Button>
              </div>
              <button v-for="item in sessions.filter(entry => entry.workspace === path)" :key="item.id"
                class="flex w-full items-center gap-4 rounded-md px-2.5 py-2 text-left text-sm hover:bg-accent/60 disabled:opacity-60"
                :disabled="busy || item.locked" :title="item.locked ? t('catalog.sessions.open') : item.title"
                @click="server.openWorkspace(path, item.id)">
                <LockKeyhole v-if="item.locked" class="size-3.5 shrink-0" />
                <span class="min-w-0 flex-1 truncate">{{ item.title || t('catalog.sessions.untitled') }}</span>
                <time class="text-muted-foreground text-xs" :title="item.updatedUtc ?? ''">{{ date(item.updatedUtc) }}</time>
              </button>
              <p v-if="!loading && !filter && !sessions.some(item => item.workspace === path)" class="text-muted-foreground px-2 py-3 text-sm">
                {{ t('catalog.sessions.empty') }}
              </p>
            </section>
          </template>
        </div>
      </div>



    </main>
  </div>
</template>

<style scoped>
.workspace-page {
  background: var(--site-bg);
}
.mark {
  color: var(--site-accent);
  background: radial-gradient(closest-side, color-mix(in srgb, currentColor 12%, transparent), transparent);
}
.mark::before,
.mark::after {
  content: '';
  position: absolute;
  inset: 14%;
  border: 1px solid color-mix(in srgb, currentColor 22%, transparent);
  transform: rotate(45deg);
}
.mark::after {
  inset: 5%;
  border-color: color-mix(in srgb, currentColor 10%, transparent);
}
</style>
