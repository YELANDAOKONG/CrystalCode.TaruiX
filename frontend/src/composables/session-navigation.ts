import { computed, inject, provide, ref, shallowRef, type InjectionKey, type Ref } from 'vue'
import { server } from '@/app/server'
import { t } from '@/i18n'

type Action = 'close' | 'switch' | 'new'
type Request = { sessionId: string | null; action: Action; proceed: () => void }
const key: InjectionKey<{
  draft: Ref<boolean>
  request: (action: Action, proceed: () => void) => void
}> = Symbol('session-navigation')

export function provideSessionNavigation() {
  const draft = ref(false)
  const pending = shallowRef<Request | null>(null)
  const model = server.model
  const busy = computed(() => model.turnActive || model.activity === 'compacting' || model.queue.length > 0 || model.interactions.length > 0)
  const title = computed(() => t(`desktop.${pending.value?.action ?? 'close'}`))
  const description = computed(() => {
    if (!busy.value) return t('desktop.leaveWarning')
    return pending.value?.action === 'close' ? t('desktop.busyLocal') : t('desktop.switchBusy')
  })
  function request(action: Action, proceed: () => void) {
    if (server.workspace.value && (busy.value || draft.value || model.conversation.length)) {
      pending.value = { sessionId: model.sessionId, action, proceed }
    } else {
      proceed()
    }
  }
  function confirm() {
    const action = pending.value
    pending.value = null
    if (action && action.sessionId === model.sessionId) action.proceed()
  }
  provide(key, { draft, request })
  return { pending, title, description, confirm }
}

export function useSessionNavigation() {
  return inject(key)!
}
