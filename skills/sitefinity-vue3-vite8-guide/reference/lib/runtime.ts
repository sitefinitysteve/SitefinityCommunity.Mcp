import './styles/globals.css'
import { mountAllWidgets } from './widget-registry'
import { reportError } from './error-reporting'

// ── Widget Map ──────────────────────────────────────────────────
// Maps CSS selectors to dynamic imports. When scanAndMount() finds
// a matching element in the DOM, it loads only that widget's chunk.
// Add new widgets here as you build them.
const widgetMap: Record<string, () => Promise<any>> = {
  '[data-widget="faq"]': () => import('../widgets/Mvc/Views/Faq'),
  // '[data-widget="hero"]':  () => import('../widgets/Mvc/Views/Hero'),
  // '[data-widget="stats"]': () => import('../widgets/Mvc/Views/Stats'),
}

// Track which selectors have had their chunks loaded to avoid duplicate imports.
const loadedSelectors = new Set<string>()

function scanAndMount() {
  for (const [selector, loader] of Object.entries(widgetMap)) {
    if (!loadedSelectors.has(selector) && document.querySelector(selector)) {
      loadedSelectors.add(selector)
      loader().catch((err) => {
        // Remove from loaded set so the next scan retries
        loadedSelectors.delete(selector)
        console.error(`[Vue3] Failed to load chunk for ${selector}:`, err)
        // A caught rejection never reaches window.onunhandledrejection - report it explicitly.
        // A chunk that 404s after a bad deploy is a whole widget that silently never renders.
        reportError(err, { context: 'vue3-runtime:chunk-load', selector })
      })
    }
  }
}

// Initial mount — scan DOM for widget mount points and load their chunks
if (document.readyState === 'loading') {
  document.addEventListener('DOMContentLoaded', scanAndMount)
} else {
  scanAndMount()
}

// ── Design Mode Watcher ─────────────────────────────────────────
// When Sitefinity's page editor injects a widget via XHR, the DOM
// changes but no page navigation occurs. This MutationObserver
// detects new widget elements and triggers chunk loading + mounting.
function initDesignModeWatcher() {
  // .sfPageEditor is the body class Sitefinity adds in edit mode
  if (!document.querySelector('.sfPageEditor')) return

  // Debounce: Sitefinity's editor fires many rapid DOM mutations
  // (tooltips, selection chrome, panels). Batch into one scan per frame.
  let scanPending = false
  const observer = new MutationObserver(() => {
    if (scanPending) return
    scanPending = true
    requestAnimationFrame(() => {
      scanPending = false
      scanAndMount()       // Load chunks for NEW widget types
      mountAllWidgets()    // Re-mount for new instances of EXISTING types
    })
  })

  observer.observe(document.body, { childList: true, subtree: true })
}

if (document.readyState === 'loading') {
  document.addEventListener('DOMContentLoaded', initDesignModeWatcher)
} else {
  initDesignModeWatcher()
}
