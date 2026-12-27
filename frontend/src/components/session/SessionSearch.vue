<script setup lang="ts">
import { ref } from 'vue'
import { Search, X } from '@lucide/vue'
import { t } from '@/i18n'

const filter = defineModel<string>({ required: true })
const input = ref<HTMLInputElement>()

function clear() {
  filter.value = ''
  input.value?.focus()
}
</script>

<template>
  <div class="session-search">
    <Search class="text-muted-foreground size-4 shrink-0" aria-hidden="true" />
    <input ref="input" v-model="filter" type="text" role="searchbox" inputmode="search" autocomplete="off" spellcheck="false"
      :placeholder="t('desktop.filter')" :aria-label="t('desktop.filter')" @keydown.esc="filter = ''" />
    <button v-if="filter" type="button" class="text-muted-foreground hover:text-foreground grid size-7 shrink-0 place-items-center rounded-sm"
      :aria-label="t('desktop.clearSearch')" @click="clear"><X class="size-4" /></button>
  </div>
</template>

<style scoped>
.session-search {
  display: flex;
  align-items: center;
  min-width: 0;
  flex: 1;
  gap: 10px;
  min-height: 2.25rem;
  border-radius: .625rem;
  padding: 0 12px;
  background: var(--field, var(--background));
  border: 1px solid var(--input);
}
.session-search:focus-within {
  border-color: var(--ring);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--ring) 23%, transparent);
}
.session-search input {
  appearance: none;
  -webkit-appearance: none;
  flex: 1 1 0%;
  min-width: 0;
  width: 0;
  padding: 0;
  margin: 0;
  border: 0;
  outline: none;
  background: transparent;
  color: var(--foreground);
  font-size: 0.875rem;
  line-height: 1.5;
}
.session-search input::placeholder {
  color: var(--muted-foreground);
  opacity: 1;
}
</style>
