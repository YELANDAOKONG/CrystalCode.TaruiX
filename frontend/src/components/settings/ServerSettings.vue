<script setup lang="ts">
import { computed, onScopeDispose, ref } from 'vue'
import { LogOut } from '@lucide/vue'
import {
  AlertDialog, AlertDialogContent, AlertDialogHeader, AlertDialogTitle, AlertDialogDescription,
  AlertDialogFooter, AlertDialogCancel, AlertDialogAction,
} from '@/components/ui/alert-dialog'
import { useSessionNavigation } from '@/composables/session-navigation'
import { server } from '@/app/server'
import HistorySettings from './HistorySettings.vue'
import AdminPanel from '@/components/session/AdminPanel.vue'
import { Button } from '@/components/ui/button'
import { t, type MessageKey } from '@/i18n'
import { buildSections } from '@/session/build'

const emit = defineEmits<{ leave: [] }>()

const sections = computed(() => {
  const build = server.info.value?.build
  return build ? buildSections(build) : { build: [], host: [] }
})

// When the server process started, with how long it has been running. The
// duration moves, so a clock ticks it once a minute.
const now = ref(Date.now())
const clock = setInterval(() => (now.value = Date.now()), 60_000)
onScopeDispose(() => clearInterval(clock))

const started = computed(() => {
  const iso = server.info.value?.startedUtc
  const at = iso ? new Date(iso) : null
  if (!at || Number.isNaN(at.getTime())) return null
  const minutes = Math.max(0, Math.floor((now.value - at.getTime()) / 60_000))
  const days = Math.floor(minutes / 1_440)
  const hours = Math.floor((minutes % 1_440) / 60)
  const text = days > 0 ? t('settings.server.uptime.days', { days, hours }) : hours > 0 ? t('settings.server.uptime.hours', { hours, minutes: minutes % 60 }) : t('settings.server.uptime.minutes', { minutes })
  return { when: at.toLocaleString(), uptime: text }
})

const navigation = useSessionNavigation()
function disconnect(): void {
  if (server.workspace.value) {
    navigation.request('close', leave)
    return
  }
  if (server.desktop && (server.model.turnActive || server.model.queue.length || server.model.interactions.length)) {
    confirmLeave.value = true
    return
  }
  leave()
}

const confirmLeave = ref(false)
function leave(): void {
  emit('leave')
  void server.leave()
}
</script>

<template>
  <div class="space-y-6">
    <section aria-labelledby="conn-heading" class="space-y-2">
      <h3 id="conn-heading" class="text-sm font-medium">{{ t('settings.server.section.connection') }}</h3>
      <dl class="grid grid-cols-[7.5rem_1fr] gap-x-4 gap-y-1.5 text-sm">
        <dt class="text-muted-foreground">{{ t('settings.server.connected') }}</dt>
        <dd class="min-w-0 font-mono text-xs leading-5 break-all">{{ server.workspace.value ?? server.target.value?.url }}</dd>
        <template v-if="started">
          <dt class="text-muted-foreground">{{ t('settings.server.started') }}</dt>
          <dd class="min-w-0 text-sm break-words">{{ started.when }} <span class="text-muted-foreground">({{ started.uptime }})</span></dd>
        </template>
        <template v-if="server.model.chrome?.workspace">
          <dt class="text-muted-foreground">{{ t('settings.server.workspace') }}</dt>
          <dd class="min-w-0 font-mono text-xs leading-5 break-all">{{ server.model.chrome.workspace }}</dd>
        </template>
      </dl>
    </section>

    <HistorySettings v-if="server.workspace.value" />

    <section v-if="sections.build.length" aria-labelledby="build-heading" class="space-y-2">
      <h3 id="build-heading" class="text-sm font-medium">{{ t('settings.server.section.build') }}</h3>
      <dl class="grid grid-cols-[7.5rem_1fr] gap-x-4 gap-y-1.5 text-sm">
        <template v-for="row in sections.build" :key="row.key">
          <dt class="text-muted-foreground">{{ t(`settings.server.build.${row.key}` as MessageKey) }}</dt>
          <dd class="min-w-0" :class="row.mono ? 'font-mono text-xs leading-5 break-all' : 'break-words'">{{ row.value }}</dd>
        </template>
      </dl>
    </section>

    <section v-if="sections.host.length" aria-labelledby="host-heading" class="space-y-2">
      <h3 id="host-heading" class="text-sm font-medium">{{ t('settings.server.section.host') }}</h3>
      <dl class="grid grid-cols-[7.5rem_1fr] gap-x-4 gap-y-1.5 text-sm">
        <template v-for="row in sections.host" :key="row.key">
          <dt class="text-muted-foreground">{{ t(`settings.server.build.${row.key}` as MessageKey) }}</dt>
          <dd class="min-w-0 break-words">{{ row.value }}</dd>
        </template>
      </dl>
    </section>

    <Button variant="outline" class="h-10 sm:h-9" :disabled="server.closing.value" @click="disconnect">
      <LogOut class="size-4" />
      {{ server.workspace.value ? t('desktop.close') : t('settings.server.disconnect') }}
    </Button>
    <AlertDialog v-model:open="confirmLeave">
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{{ t('settings.server.disconnect') }}</AlertDialogTitle>
          <AlertDialogDescription>{{ t('desktop.busyRemote') }}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{{ t('common.cancel') }}</AlertDialogCancel>
          <AlertDialogAction @click="leave">{{ t('common.confirm') }}</AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
    <AdminPanel v-if="!server.workspace.value" />
  </div>
</template>
