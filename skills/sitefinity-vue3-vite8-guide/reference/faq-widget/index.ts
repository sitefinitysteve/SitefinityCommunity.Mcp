import { mountWidget } from '@/mount'
import { registerWidget } from '@/widget-registry'
import FaqApp from './FaqApp.vue'

function mount() {
  document.querySelectorAll<HTMLElement>('[data-widget="faq"]').forEach(el => {
    // Skip already-mounted elements (prevents double-mounting in design mode)
    if (el.dataset.vueMounted) return
    el.dataset.vueMounted = 'true'

    // Parse the JSON config from the data island. Accept both island styles:
    // <template class="widget-config"> and <script type="application/json" class="widget-config">
    const configEl = el.querySelector('template.widget-config, script.widget-config')
    let config = {}
    try {
      config = JSON.parse(configEl?.innerHTML || '{}')
    } catch (e) {
      console.error('[FAQ] Failed to parse widget config:', e)
    }

    // createApp + error sink + mount, in one place (see SKILL.md section 7, "mount.ts")
    mountWidget(el, FaqApp, { serverData: config })
  })
}

registerWidget(mount)
