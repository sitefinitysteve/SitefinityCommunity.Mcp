import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import tailwindcss from '@tailwindcss/vite'
import { resolve } from 'path'

// ── Vite Plugin: IIS Compatibility ──────────────────────────────────
// IIS blocks colons in URL paths. Vite's Vue plugin uses a virtual module
// "\0plugin-vue:export-helper" which becomes /@id/__x00__plugin-vue:export-helper.
// This plugin rewrites the import to use hyphens instead, avoiding the colon.
function iisCompatPlugin() {
  const COLON_PATTERN = /plugin-vue:export-helper/g
  const COMPAT_NAME = 'plugin-vue--export-helper'
  const COMPAT_ID = '\0' + COMPAT_NAME
  const helperCode = `export default (sfc, props) => {
  const target = sfc.__vccOpts || sfc;
  for (const [key, val] of props) { target[key] = val; }
  return target;
};`

  return {
    name: 'iis-compat',
    enforce: 'post' as const,
    transform(code: string, _id: string) {
      if (COLON_PATTERN.test(code)) {
        COLON_PATTERN.lastIndex = 0
        return code.replace(COLON_PATTERN, COMPAT_NAME)
      }
    },
    resolveId(id: string) {
      if (id === COMPAT_ID || id === COMPAT_NAME) return COMPAT_ID
    },
    load(id: string) {
      // Vite 8 (Rolldown) requires moduleType for virtual modules returning JS
      if (id === COMPAT_ID) return { code: helperCode, moduleType: 'js' }
    }
  }
}

// ── Vite Plugin: CORS Headers ───────────────────────────────────────
// Dev server runs on a different origin (e.g. localhost:5173) than the
// Sitefinity site (e.g. dev.yourapp.com). CORS headers let the browser
// load modules cross-origin during development.
function devCorsPlugin() {
  return {
    name: 'dev-cors',
    configureServer(server: any) {
      server.middlewares.use((_req: any, res: any, next: any) => {
        res.setHeader('Access-Control-Allow-Origin', '*')
        res.setHeader('Access-Control-Allow-Methods', 'GET, OPTIONS')
        res.setHeader('Access-Control-Allow-Private-Network', 'true')
        next()
      })
    }
  }
}

// ── Vite Plugin: Razor View Reload ──────────────────────────────────
// Vite only watches its own module graph (.vue, .ts, .css). This plugin
// watches .cshtml files and triggers a full page reload when they change,
// so you don't have to manually refresh after editing Razor views.
function cshtmlReloadPlugin() {
  return {
    name: 'cshtml-reload',
    configureServer(server: any) {
      const viewsDir = resolve(import.meta.dirname, '../../Mvc/Views')
      server.watcher.add(viewsDir + '/**/*.cshtml')
      server.watcher.on('change', (file: string) => {
        if (file.endsWith('.cshtml')) {
          const ws = server.hot ?? server.ws
          ws.send({ type: 'full-reload', path: '*' })
        }
      })
    }
  }
}

export default defineConfig(({ mode }) => ({
  appType: 'custom',  // No index.html generation — Sitefinity serves the HTML

  // Production base path — tells Vite where chunks live so modulepreload
  // hints resolve correctly. Without this, preload hints use root-relative
  // paths (/chunks/...) instead of the actual deployment path.
  // Dev mode uses '/' since the Vite dev server serves from its own origin.
  base: mode === 'development'
    ? '/'
    : '/ResourcePackages/MyTheme/assets/dist/vue3/',

  plugins: [
    vue(),
    tailwindcss(),
    mode === 'development' && devCorsPlugin(),
    mode === 'development' && iisCompatPlugin(),
    mode === 'development' && cshtmlReloadPlugin()
  ],

  resolve: {
    alias: {
      '@': resolve(import.meta.dirname, 'assets/src/vue3/lib')
    }
  },

  // Vue 3 requires process.env.NODE_ENV for tree-shaking in non-standard
  // build modes (lib/app without an index.html). Without this, the Vue
  // runtime includes dev-only code in production builds.
  define: {
    'process.env.NODE_ENV': JSON.stringify(
      mode === 'development' ? 'development' : 'production'
    )
  },

  // Isolate from any parent postcss.config.js — Tailwind v4 uses its
  // Vite plugin instead of PostCSS.
  css: {
    postcss: {}
  },

  // ── Dev Server ────────────────────────────────────────────────────
  // Only used when running `npm run dev:hmr` for hot module replacement.
  // See Section 13 for full HMR setup instructions.
  server: {
    host: '0.0.0.0',
    port: 5173,
    strictPort: true
  },

  // ── Production Build ──────────────────────────────────────────────
  build: {
    rolldownOptions: {
      input: {
        'vue3-runtime': resolve(import.meta.dirname, 'assets/src/vue3/lib/runtime.ts')
      },
      output: {
        // Entry chunk — stable name (no hash) for the <script> tag in Vue3.cshtml
        entryFileNames: '[name].js',
        // Dynamic chunks — content hash for automatic cache busting
        chunkFileNames: 'chunks/[name]-[hash].js',
        // CSS output — stable name, cache-busted via querystring in Vue3.cshtml
        assetFileNames: 'vue3-runtime.[ext]',

        // ── Rolldown Code Splitting ───────────────────────────────
        // Groups are evaluated by priority (higher wins). Each group
        // extracts matching modules into a shared chunk so they're
        // downloaded once and cached across pages.
        //
        // To disable code splitting (single-file output), set:
        //   codeSplitting: false
        // All dynamic import() calls are inlined — zero runtime change.
        codeSplitting: {
          groups: [
            // Vue 3 core + Reka UI (shadcn-vue's headless layer)
            { name: 'vendor-vue', test: /node_modules[\\/](vue|@vue|reka-ui)/, priority: 20 },
            // shadcn-vue UI components — shared by many widgets
            { name: 'shadcn-ui', test: /[\\/]components[\\/]ui[\\/]/, priority: 15 },
            // Auto-extract code shared by 2+ widget chunks
            { name: 'common', minShareCount: 2, minSize: 10000, priority: 5 }
          ]
        }
      }
    } as any,  // Vite types omit 'input' from rolldownOptions; Rolldown accepts it at runtime
    outDir: './assets/dist/vue3',
    emptyOutDir: true,
    cssCodeSplit: false  // Single CSS file — simpler to manage
  }
}))
