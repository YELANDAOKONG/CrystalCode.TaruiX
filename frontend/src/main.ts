import { createApp } from 'vue'
import './style.css'
import { isTauri } from '@tauri-apps/api/core'
import { getCurrentWindow } from '@tauri-apps/api/window'
import App from './App.vue'
import { server } from './app/server'
import { initI18n } from './i18n'
import { initTheme, isDark } from './theme/theme'
import { initAppearance } from './theme/appearance'
import { prepareOffline } from './offline'

initTheme()
// The native window defaults to white until the first frame paints. Match it to
// the app background so a cold start does not flash white on dark systems.
if (isTauri()) void getCurrentWindow().setBackgroundColor(isDark.value ? '#171a20' : '#eef1f4').catch(() => {})
void initAppearance()
initI18n()
createApp(App).mount('#app')
void server.start()
if (!server.desktop) prepareOffline()
