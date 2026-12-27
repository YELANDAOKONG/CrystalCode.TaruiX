<script setup lang="ts">
import { computed } from 'vue'
import { Folder, RotateCw, TriangleAlert } from '@lucide/vue'
import { server } from '@/app/server'
import { Button } from '@/components/ui/button'
import {
  AlertDialog, AlertDialogCancel, AlertDialogContent, AlertDialogDescription,
  AlertDialogFooter, AlertDialogHeader, AlertDialogTitle,
} from '@/components/ui/alert-dialog'
import { t, type MessageKey } from '@/i18n'

const problem = server.desktopError
const titles = {
  open: 'desktop.openError',
  close: 'desktop.closeError',
  history: 'desktop.historyError',
  picker: 'desktop.pickerError',
  action: 'desktop.actionError',
} as const satisfies Record<NonNullable<typeof problem.value>['reason'], MessageKey>

const missingChatGpt = computed(() => /integration ['"]chatgpt['"].*not registered/i.test(problem.value?.detail ?? ''))

function retry() {
  const run = problem.value?.retry
  problem.value = null
  void run?.()
}
</script>

<template>
  <AlertDialog v-if="problem" :open="true" @update:open="open => { if (!open) problem = null }">
    <AlertDialogContent class="max-h-[85dvh] gap-5 overflow-y-auto sm:max-w-[28rem]">
      <AlertDialogHeader class="min-w-0 gap-3 text-left">
        <div class="flex items-center gap-3">
          <span class="bg-destructive/10 text-destructive grid size-9 shrink-0 place-items-center rounded-full">
            <TriangleAlert class="size-5" aria-hidden="true" />
          </span>
          <AlertDialogTitle class="text-lg leading-6">{{ t(titles[problem.reason]) }}</AlertDialogTitle>
        </div>
        <AlertDialogDescription as-child>
          <div class="space-y-3 text-sm leading-6">
            <p v-if="problem.path" dir="ltr" class="flex items-start gap-2 text-xs break-all">
              <Folder class="mt-0.5 size-3.5 shrink-0" />{{ problem.path }}
            </p>
            <div v-if="missingChatGpt" class="space-y-1">
              <p class="text-foreground font-medium">{{ t('desktop.chatgptError') }}</p>
              <p>{{ t('desktop.chatgptHint') }}</p>
            </div>
            <p class="bg-muted text-foreground max-h-[36dvh] overflow-auto rounded-md px-3 py-2.5 select-text whitespace-pre-wrap [overflow-wrap:anywhere]">{{ problem.detail || t('error.other') }}</p>
          </div>
        </AlertDialogDescription>
      </AlertDialogHeader>
      <AlertDialogFooter>
        <AlertDialogCancel>{{ t('common.close') }}</AlertDialogCancel>
        <Button v-if="problem.retry" :disabled="server.closing.value" @click="retry">
          <RotateCw />{{ t('common.retry') }}
        </Button>
      </AlertDialogFooter>
    </AlertDialogContent>
  </AlertDialog>
</template>
