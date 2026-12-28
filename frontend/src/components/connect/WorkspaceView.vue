<script setup lang="ts">
import { computed, nextTick, ref, shallowRef } from 'vue'
import { refDebounced } from '@vueuse/core'
import { invoke } from '@tauri-apps/api/core'
import { ChevronDown, Ellipsis, Folder, FolderOpen, FolderPlus, Globe, House, Layers, LockKeyhole, Plus, RefreshCw, Settings2, X } from '@lucide/vue'
import LaunchOptions from './LaunchOptions.vue'
import LanguageMenu from '@/components/common/LanguageMenu.vue'
import LogoMark from '@/components/common/LogoMark.vue'
import ThemeMenu from '@/components/common/ThemeMenu.vue'
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover'
import HistorySettings from '@/components/settings/HistorySettings.vue'
import { projectPageSize, useHistory, usePage, type HistoryItem } from '@/composables/history'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Spinner } from '@/components/ui/spinner'
import SessionSearch from '@/components/session/SessionSearch.vue'
import SessionCategories from '@/components/session/SessionCategories.vue'
import type { SessionCategory, SessionLaunchOptions } from '@/protocol/types'
import { callBridge } from '@/connection/desktop'
import { server } from '@/app/server'
import { t } from '@/i18n'

const picking = ref(false)
const { recent: allProjects, closing } = server
const recent = computed(() => allProjects.value.filter(path => path !== space.value))

const overrides = ref<SessionLaunchOptions>({})

function openSession(path: string, resume?: string) {
  return server.openWorkspace(path, resume, false, { ...overrides.value })
}

async function chooseFolder() {
  picking.value = true
  try {
    const path = await invoke<string | null>('choose_workspace')
    if (path) await openSession(path)
  } catch (error) {
    server.showDesktopError('picker', error, chooseFolder)
  } finally {
    picking.value = false
  }
}

function folderName(path: string) {
  return path.split(/[\\/]/).filter(Boolean).at(-1) || path
}

const projects = usePage(recent, projectPageSize)
const project = ref('')
const { space, history, counts, total, filter, category, loading, refresh, loadPage } = useHistory(project)
const projectName = computed(() => project.value && project.value === space.value ? t('desktop.space') : folderName(project.value))
const showLoading = refDebounced(loading, 180)
const moving = ref('')
const busy = computed(() => server.phase.value === 'connecting' || closing.value || picking.value || !!moving.value)
const menu = shallowRef<{ item: HistoryItem; anchor: HTMLElement } | null>(null)
const groups = ['interactive', 'automation', 'archived'] as const
const sections = computed(() => {
  const grouped = new Map<string, HistoryItem[]>()
  for (const item of history.value) {
    const rows = grouped.get(item.workspace)
    if (rows) rows.push(item)
    else grouped.set(item.workspace, [item])
  }
  return Array.from(grouped, ([path, rows]) => ({ path, rows }))
})

const categoryName = (value: SessionCategory) => t(`catalog.sessions.${value}`)

async function move(item: HistoryItem, value: SessionCategory | null) {
  if (busy.value || item.locked || loading.value) return
  moving.value = item.id
  try {
    await callBridge('crystal.history.move', { id: item.id, category: value })
    await refresh()
  } catch (error) {
    server.showDesktopError('action', error, undefined, item.workspace)
  } finally {
    moving.value = ''
  }
}

async function closeMenu() {
  const anchor = menu.value?.anchor
  menu.value = null
  await nextTick()
  anchor?.focus({ preventScroll: true })
}

function selectProject(path: string) {
  project.value = path
  filter.value = ''
}

function forget(path: string) {
  server.forgetWorkspace(path)
  if (path === project.value) selectProject('')
  else void refresh()
}

const dayFormatter = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric' })
function date(iso: string | null) {
  return iso ? dayFormatter.format(new Date(iso)) : ''
}
</script>

<template>
  <div class="workspace-page flex h-dvh flex-col overflow-hidden">
    <header class="flex shrink-0 items-center gap-1 px-5 py-3">
      <LogoMark v-if="allProjects.length" class="mr-1 size-5!" />
      <span v-if="allProjects.length" class="mr-auto text-sm font-semibold">{{ t('app.name') }}</span>
      <div v-else class="mr-auto" />
      <Button v-if="!allProjects.length" size="icon" variant="ghost" :disabled="loading || busy"
        :title="t('desktop.refresh')" :aria-label="t('desktop.refresh')" @click="refresh">
        <Spinner v-if="loading && showLoading" /><RefreshCw v-else />
      </Button>
      <Popover>
        <PopoverTrigger as-child>
          <Button variant="ghost" size="icon" :aria-label="t('desktop.listSettings')" :title="t('desktop.listSettings')"><Settings2 /></Button>
        </PopoverTrigger>
        <PopoverContent align="end"><HistorySettings /></PopoverContent>
      </Popover>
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

    <main class="mx-auto min-h-0 w-full flex-1 px-4 sm:px-6"
      :class="allProjects.length ? 'flex max-w-[66rem] flex-col pt-[clamp(0rem,5dvh,3rem)] pb-3' : 'grid place-items-center overflow-y-auto pb-[10vh]'">
      <div v-if="!allProjects.length" class="flex flex-col items-center text-center">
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
        <Button variant="ghost" class="mt-2" :disabled="busy || !space" @click="openSession(space)">
          <House />{{ t('desktop.space') }}
        </Button>
      </div>
      <div v-else class="grid min-h-0 min-w-0 flex-1 grid-cols-1 grid-rows-[minmax(0,1fr)] gap-7 lg:grid-cols-[15rem_minmax(0,1fr)]">
        <aside class="hidden min-h-0 min-w-0 lg:flex lg:flex-col" :aria-label="t('desktop.projects')">
          <div class="text-muted-foreground mb-3 flex h-9 items-center justify-between pl-2 text-[13px] font-medium">
            <h2>{{ t('desktop.projects') }} <span class="ml-1 text-xs font-normal tabular-nums">{{ recent.length }}</span></h2>
            <Button variant="ghost" size="icon-sm" :title="t('desktop.open')" :aria-label="t('desktop.open')" :disabled="busy" @click="chooseFolder">
              <FolderPlus />
            </Button>
          </div>
          <Button variant="ghost" :aria-pressed="!project" class="mb-1 w-full justify-start" :class="{ 'bg-accent': !project }" @click="selectProject('')">
            <Layers />{{ t('desktop.all') }}
          </Button>
          <Button variant="ghost" :disabled="!space" :aria-pressed="!!space && project === space" :title="space"
            class="mb-1 w-full justify-start disabled:opacity-100" :class="{ 'bg-accent': space && project === space }" @click="selectProject(space)">
            <House />{{ t('desktop.space') }}
          </Button>
          <div class="min-h-0 flex-1 overflow-x-hidden overflow-y-auto overscroll-contain pr-1 pb-4" data-projects-scroll>
            <div v-for="path in projects.visible.value" :key="path" class="group mb-1 flex items-center gap-1 rounded-md hover:bg-accent/60" :class="{ 'bg-accent': project === path }">
              <button class="flex min-w-0 flex-1 items-center gap-2.5 rounded-md px-3 py-2 text-left text-sm" :aria-pressed="project === path" :title="path" @click="selectProject(path)">
                <Folder class="text-muted-foreground size-4 shrink-0" />
                <span class="truncate">{{ folderName(path) }}</span>
              </button>
              <Button variant="ghost" size="icon-sm" class="shrink-0 opacity-60 group-hover:opacity-100 focus-visible:opacity-100 pointer-fine:opacity-0"
                :title="t('desktop.forget')" :aria-label="t('desktop.forget') + ' · ' + folderName(path)" :disabled="busy" @click="forget(path)">
                <X />
              </Button>
            </div>
            <Button v-if="projects.remaining.value" variant="ghost" class="mt-1 w-full text-xs" @click="projects.more">
              <ChevronDown />{{ t('desktop.moreProjects', { count: projects.remaining.value }) }}
            </Button>
          </div>
        </aside>

        <div class="flex min-h-0 min-w-0 flex-col">
          <div class="mb-3 shrink-0 flex items-center justify-between gap-3">
            <h1 class="truncate text-xl font-semibold tracking-tight" :title="project">{{ project ? projectName : t('desktop.sessions') }}</h1>
            <LaunchOptions v-model="overrides" class="ml-auto" :disabled="busy" />
            <Button :disabled="busy" @click="project ? openSession(project) : chooseFolder()">
              <Spinner v-if="busy" />
              <Plus v-else-if="project" />
              <FolderOpen v-else />
              {{ project ? t('desktop.new') : t('desktop.open') }}
            </Button>
          </div>
          <div class="flex shrink-0 gap-2">
            <DropdownMenu>
              <DropdownMenuTrigger as-child>
                <Button variant="outline" class="max-w-[42%] lg:hidden"><Folder /><span class="truncate">{{ project ? projectName : t('desktop.all') }}</span><ChevronDown /></Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent align="start" class="max-h-[min(60dvh,var(--reka-dropdown-menu-content-available-height))] max-w-[90vw] overflow-y-auto">
                <DropdownMenuItem @select="selectProject('')"><Layers />{{ t('desktop.all') }}</DropdownMenuItem>
                <DropdownMenuItem :disabled="!space" :title="space" @select="selectProject(space)"><House />{{ t('desktop.space') }}</DropdownMenuItem>
                <DropdownMenuItem v-for="path in projects.visible.value" :key="path" :title="path" @select="selectProject(path)">
                  <Folder />{{ folderName(path) }}
                </DropdownMenuItem>
                <DropdownMenuItem v-if="projects.remaining.value" @select.prevent="projects.more">
                  <ChevronDown />{{ t('desktop.moreProjects', { count: projects.remaining.value }) }}
                </DropdownMenuItem>
                <DropdownMenuItem :disabled="busy" @select="chooseFolder"><FolderPlus />{{ t('desktop.open') }}</DropdownMenuItem>
                <DropdownMenuItem v-if="project && project !== space" @select="forget(project)"><X />{{ t('desktop.forget') }}</DropdownMenuItem>
              </DropdownMenuContent>
            </DropdownMenu>
            <SessionSearch v-model="filter" />
            <Button size="icon" variant="outline" :title="t('desktop.refresh')" :aria-label="t('desktop.refresh')"
              :disabled="loading || busy" @click="refresh">
              <Spinner v-if="loading && showLoading" />
              <RefreshCw v-else />
            </Button>
          </div>
          <SessionCategories v-model="category" class="my-3" :counts="counts" />
          <div ref="list" data-sessions-scroll tabindex="0" role="region" :aria-label="t('desktop.sessions')" :aria-busy="loading"
            class="min-h-0 flex-1 overflow-x-hidden overflow-y-auto overscroll-contain rounded-md pr-1 pb-6 focus-visible:outline-ring">
            <p v-if="!loading && !sections.length" role="status" class="text-muted-foreground py-12 text-center text-sm">{{ t('desktop.noResults') }}</p>
            <section v-for="{ path, rows } in sections" :key="path" class="mt-4 first:mt-0">
              <div class="mb-1 flex items-center gap-2 px-2 text-[13px]">
                <FolderOpen class="text-muted-foreground size-4 shrink-0" />
                <h2 v-if="!project" class="max-w-[48%] truncate font-medium">{{ path === space ? t('desktop.space') : folderName(path) }}</h2>
                <span dir="ltr" class="text-muted-foreground min-w-0 flex-1 truncate text-xs" :title="path">{{ path }}</span>
                <Button v-if="!project" variant="ghost" class="h-7 text-xs" :disabled="busy" @click="openSession(path)">
                  <Plus />{{ t('desktop.new') }}
                </Button>
              </div>
              <div v-for="item in rows" :key="item.id" class="group flex min-w-0 items-center gap-1 rounded-md pr-1 hover:bg-accent/60 focus-within:bg-accent/60">
                <button class="flex min-w-0 flex-1 items-center gap-3 rounded-md px-2.5 py-2 text-left text-sm disabled:opacity-60"
                  :disabled="busy || item.locked || loading" :title="item.locked ? t('catalog.sessions.open') : item.title"
                  @click="openSession(path, item.id)">
                  <span v-if="item.locked" class="text-foreground inline-flex shrink-0 items-center gap-1 text-xs">
                    <LockKeyhole class="size-3.5" />{{ t('catalog.sessions.open') }}
                  </span>
                  <span class="min-w-0 flex-1 truncate">{{ item.title || t('catalog.sessions.untitled') }}</span>
                  <span v-if="!item.locked && category === 'any' && item.category !== 'interactive'" class="text-muted-foreground bg-accent shrink-0 rounded-sm px-1.5 py-0.5 text-xs">{{ categoryName(item.category) }}</span>
                  <time v-if="!item.locked" class="text-muted-foreground shrink-0 text-xs tabular-nums" :title="item.updatedUtc ?? ''">{{ date(item.updatedUtc) }}</time>
                </button>
                <Button size="icon-sm" variant="ghost" class="text-muted-foreground shrink-0" :disabled="busy || item.locked || loading"
                  :title="t('catalog.sessions.move')" :aria-label="t('catalog.sessions.move') + ' · ' + item.title"
                  aria-haspopup="menu" :aria-expanded="menu?.item.id === item.id" @click="menu = { item, anchor: $event.currentTarget as HTMLElement }">
                  <Spinner v-if="moving === item.id" /><Ellipsis v-else />
                </Button>
              </div>
            </section>
            <Button v-if="history.length < total" variant="ghost" class="mt-2 w-full text-sm" :disabled="loading || busy" @click="loadPage(history.length)">
              <Spinner v-if="loading" /><ChevronDown v-else />{{ t('desktop.moreSessions', { count: total - history.length }) }}
            </Button>
          </div>
          <DropdownMenu v-if="menu" default-open @update:open="!$event && closeMenu()">
            <DropdownMenuContent :reference="menu.anchor" align="end" :aria-label="t('catalog.sessions.move')">
              <DropdownMenuLabel>{{ t('catalog.sessions.move') }}</DropdownMenuLabel>
              <DropdownMenuItem v-for="group in groups" :key="group" @select="menu && move(menu.item, group)">
                {{ categoryName(group) }}
              </DropdownMenuItem>
              <DropdownMenuSeparator />
              <DropdownMenuItem @select="menu && move(menu.item, null)">
                {{ t('catalog.sessions.default', { category: categoryName(menu.item.defaultCategory) }) }}
              </DropdownMenuItem>
            </DropdownMenuContent>
          </DropdownMenu>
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
