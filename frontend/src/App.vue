<script setup lang="ts">
import { computed, ref, watch, watchEffect } from 'vue'
import { useMediaQuery } from '@vueuse/core'
import { server } from '@/app/server'
import ProblemToaster from '@/components/common/ProblemToaster.vue'
import DesktopErrorDialog from '@/components/connect/DesktopErrorDialog.vue'
import WorkspaceView from '@/components/connect/WorkspaceView.vue'
import ConnectView from '@/components/connect/ConnectView.vue'
import ThemeScene from '@/components/ambient/ThemeScene.vue'
import { useAppearance } from '@/theme/appearance'
import ThemeEffects from '@/components/ambient/ThemeEffects.vue'
import SessionView from '@/components/session/SessionView.vue'
import { useTitleSetting } from '@/composables/page-title'
import { t } from '@/i18n'

const { scene } = useAppearance()
const showSession = computed(() => ['live', 'reconnecting', 'closed'].includes(server.phase.value))
const page = computed(() => {
  if (showSession.value) return SessionView
  if (server.starting.value) return null
  return server.desktop && !server.remoteForm.value ? WorkspaceView : ConnectView
})
const reducedMotion = useMediaQuery('(prefers-reduced-motion: reduce)')
const direction = ref('page-forward')
watch(page, (next, previous) => {
  direction.value = next === WorkspaceView || previous === SessionView ? 'page-back' : 'page-forward'
})

// Keep the idle particles mounted while the first snapshot is loading.
const idle = computed(() => !showSession.value || !server.model.loaded || server.model.conversation.length === 0)
const { titleSetting } = useTitleSetting()

const TITLE_TEXT_LIMIT = 80
const titleSegmenter = new Intl.Segmenter(undefined, { granularity: 'grapheme' })
function titleText(value: string): string {
  // Preserve word boundaries before removing controls. Keep joiners and variation
  // selectors: they are needed by scripts and combined emoji.
  const text = value
    .replace(/\s+/g, ' ')
    .replace(/[\p{Cc}\p{Cs}\u00ad\u061c\u200b\u200e\u200f\u202a-\u202e\u2060-\u206f\ufeff]/gu, '')
    .trim()
  const characters: string[] = []
  for (const { segment } of titleSegmenter.segment(text)) {
    characters.push(segment)
    if (characters.length > TITLE_TEXT_LIMIT) {
      return `${characters.slice(0, TITLE_TEXT_LIMIT - 1).join('')}…`
    }
  }
  return text
}

const sessionTitle = computed(() => {
  const topic = titleText(server.model.chrome?.topic ?? '')
  if (topic) return topic
  const first = server.model.conversation.find((item) => item.kind === 'message' && item.role === 'user')
  return first?.kind === 'message' ? titleText(first.text) : ''
})

watchEffect(() => {
  if (titleSetting.value === 'fixed') {
    document.title = 'Crystal Code'
    return
  }

  const parts: string[] = []
  if (showSession.value) {
    if (server.phase.value === 'reconnecting') parts.push(t('title.reconnecting'))
    else if (server.phase.value === 'closed') parts.push(t('title.closed'))
    else if (server.model.interactions.length) parts.push(t('title.attention'))
    if (sessionTitle.value) parts.push(sessionTitle.value)
  } else {
    parts.push(server.desktop && !server.remoteForm.value ? t('desktop.open') : t('title.connect'))
  }

  parts.push('Crystal Code')
  document.title = parts.join(' · ')
})
</script>

<template>
  <div class="relative h-dvh overflow-clip">
    <Transition :name="direction" :css="server.desktop && !reducedMotion" @before-leave="el => el.setAttribute('inert', '')">
      <component :is="page" v-if="page" />
    </Transition>
  </div>
  <DesktopErrorDialog v-if="server.desktopError.value" />
  <ProblemToaster />
  <Teleport to="body">
    <ThemeScene v-if="scene" :key="scene" :scene="scene" />
  </Teleport>
  <ThemeEffects :idle="idle" />
</template>

<style scoped>
.page-forward-enter-active,
.page-back-enter-active {
  transition: opacity 200ms ease-out, transform 220ms cubic-bezier(.2, .75, .25, 1);
}

.page-forward-leave-active,
.page-back-leave-active {
  position: absolute;
  inset: 0;
  pointer-events: none;
  transition: opacity 140ms ease-in, transform 160ms ease-in;
}

.page-forward-enter-from,
.page-back-leave-to {
  opacity: 0;
  transform: translateX(20px);
}

.page-back-enter-from,
.page-forward-leave-to {
  opacity: 0;
  transform: translateX(-20px);
}
</style>
