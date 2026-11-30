/**
 * Widget Registry — enables Vue 3 widgets to mount after XHR injection
 * in Sitefinity design mode.
 *
 * Each widget calls registerWidget(mountFn) instead of manually wiring
 * DOMContentLoaded. The registry runs the mount function immediately
 * (or on DOMContentLoaded if still loading), and stores it so the
 * design-mode MutationObserver can re-trigger all mounts when new
 * widget elements appear in the DOM.
 */

const mountFunctions: (() => void)[] = []

export function registerWidget(mountFn: () => void) {
  mountFunctions.push(mountFn)
  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', mountFn)
  } else {
    mountFn()
  }
}

export function mountAllWidgets() {
  mountFunctions.forEach(fn => fn())
}
