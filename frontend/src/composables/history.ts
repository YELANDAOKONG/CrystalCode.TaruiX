import { computed, onMounted, onScopeDispose, ref, shallowRef, useTemplateRef, watch, type Ref } from 'vue'
import { useEventListener } from '@vueuse/core'
import { server } from '@/app/server'
import { callBridge } from '@/connection/desktop'
import type { SessionCategory } from '@/protocol/types'
import { loadPreference, savePreference } from '@/connection/storage'

export const pageSizes = [5, 10, 20, 30, 50, 100]

function preference(key: string, fallback: number) {
  const saved = Number(loadPreference(key))
  const value = ref(pageSizes.includes(saved) ? saved : fallback)
  watch(value, size => {
    try {
      savePreference(key, String(size))
    } catch {
      // Keep the selected size for this window when storage is unavailable.
    }
  })
  return value
}

export const projectPageSize = preference('desktop-project-count', 10)
export const sessionPageSize = preference('desktop-session-count', 20)

export function usePage<T>(items: Readonly<Ref<T[]>>, size: Ref<number>) {
  const limit = ref(size.value)
  watch(size, reset)
  function reset() {
    limit.value = size.value
  }
  return {
    visible: computed(() => items.value.slice(0, limit.value)),
    remaining: computed(() => Math.max(0, items.value.length - limit.value)),
    more() { limit.value += size.value },
    reset,
  }
}

export interface HistoryItem {
  workspace: string
  id: string
  title: string
  updatedUtc: string | null
  category: SessionCategory
  defaultCategory: SessionCategory
  locked: boolean
}

type Counts = Record<SessionCategory | 'any', number>
interface HistoryPage {
  rows: HistoryItem[]
  projects: string[]
  counts: Counts
  total: number
}

export function useHistory(workspace: Readonly<Ref<string>>, local = false) {
  const history = shallowRef<HistoryItem[]>([])
  const counts = ref<Counts>({ any: 0, interactive: 0, automation: 0, archived: 0 })
  const total = ref(0)
  const filter = ref('')
  const loading = ref(true)

  const category = ref<SessionCategory | 'any'>('any')
  const list = useTemplateRef<HTMLElement>('list')
  let timer: ReturnType<typeof setTimeout>
  let request = 0
  watch([workspace, filter, category, sessionPageSize], () => {
    list.value?.scrollTo({ top: 0 })
    clearTimeout(timer)
    request++
    loading.value = true
    timer = setTimeout(refresh, filter.value ? 160 : 0)
  })
  onScopeDispose(() => {
    clearTimeout(timer)
    request++
  })
  function refresh() {
    return loadPage(0)
  }

  async function loadPage(offset: number) {
    clearTimeout(timer)
    const ticket = ++request
    loading.value = true
    try {
      const page = await callBridge<HistoryPage>('crystal.history', {
        hidden: local ? [] : [...server.hiddenWorkspaces], workspace: workspace.value, local, query: filter.value,
        category: category.value, offset, limit: sessionPageSize.value,
      }, AbortSignal.timeout(30_000))
      if (ticket !== request) return
      if (!local && !offset) server.seedRecent(page.projects)
      counts.value = page.counts
      total.value = page.total
      if (offset) {
        // Another client can save a session between two page requests.
        const existing = new Set(history.value.map(item => item.id))
        history.value = history.value.concat(page.rows.filter(item => !existing.has(item.id)))
      } else {
        history.value = page.rows
      }
    } catch (error) {
      if (ticket === request && !server.desktopError.value) server.showDesktopError('history', error, refresh)
    } finally {
      if (ticket === request) loading.value = false
    }
  }

  onMounted(refresh)
  useEventListener(window, 'focus', async () => {
    if (loading.value || !history.value.length || server.closing.value) return
    const ticket = request
    try {
      const locked = await callBridge<string[]>('crystal.history', { lockIds: history.value.map(item => item.id) })
      if (ticket !== request) return
      const ids = new Set(locked)
      history.value = history.value.map(item => ({ ...item, locked: ids.has(item.id) }))
    } catch (error) {
      if (ticket === request && !server.desktopError.value) server.showDesktopError('history', error, refresh)
    }
  })

  return { history, counts, total, filter, category, loading, refresh, loadPage }
}
