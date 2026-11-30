---
name: sitefinity-vue3-vite8-guide
description: Complete setup guide for adding a Vue 3 + Vite 8 (Rolldown) + Tailwind CSS v4 + shadcn-vue frontend to a classic Sitefinity MVC site - data-island widgets, code splitting, design-mode mounting, search indexing, a mount helper with a pluggable error-reporting sink (any monitoring product optional; Sentry shown as one wiring), HMR dev server, and IIS considerations. Use when building or troubleshooting this stack on Sitefinity.
---

# Vue 3 + Vite 8 + Tailwind CSS v4 on Sitefinity: A Complete Guide

> **Stack:** Sitefinity 15+ (ASP.NET MVC) | Vue 3.5 | Vite 8 (Rolldown) | Tailwind CSS v4 | shadcn-vue | TypeScript
>
> **Scope: the classic MVC renderer (.NET Framework 4.8, `MvcControllerProxy` widgets) only.** This is NOT for the Sitefinity ASP.NET Core Renderer ("Sitefinity Core", `Progress.Sitefinity.AspNetCore`), which is a separate .NET web app with its own widget model, view components, and asset pipeline - none of the controller, Razor, `Html.Script`, index-mode, or design-mode mechanics below apply there. For the React equivalent of this guide on the same classic stack see `sitefinity-react-vite8-guide`.
>
> This guide walks you through adding a modern Vue 3 frontend to a Sitefinity CMS project with production code splitting, design-mode support, search indexing, and a dev impersonation controller. Every file is included - the short core files inline, the long ones as complete copy-ready files under [`reference/`](reference/) - so you can hand this to an LLM or a developer and get a working setup. Nothing in the core path depends on an error-monitoring vendor.

---

## Table of Contents

1. [What You'll Build](#1-what-youll-build)
2. [Prerequisites](#2-prerequisites)
3. [Folder Structure](#3-folder-structure)
4. [Theme Package Setup](#4-theme-package-setup)
5. [Vite 8 Configuration](#5-vite-8-configuration)
6. [Tailwind CSS v4 + shadcn-vue](#6-tailwind-css-v4--shadcn-vue)
7. [Widget Infrastructure](#7-widget-infrastructure) (registry, runtime, `mount.ts` + error sink, base controller, `Util`)
8. [Loading Vue 3 on Pages](#8-loading-vue-3-on-pages)
9. [Your First Widget — FAQ](#9-your-first-widget--faq)
10. [Adding More Widgets](#10-adding-more-widgets)
11. [Dev Impersonation Controller](#11-dev-impersonation-controller)
12. [Build and Verify](#12-build-and-verify)
13. [Vite Dev Server with HMR](#13-vite-dev-server-with-hmr)
14. [Code Splitting Deep Dive](#14-code-splitting-deep-dive)
15. [IIS Considerations](#15-iis-considerations)
16. [Troubleshooting](#16-troubleshooting)
17. [Error Monitoring (optional)](#17-error-monitoring-optional)

[Appendix: File Checklist](#appendix-file-checklist)

---

## 1. What You'll Build

A **data-island architecture** where Sitefinity MVC controllers serialize widget configuration as JSON into the Razor view, and Vue 3 picks it up client-side.

If you've used **Inertia.js**, this will feel familiar — the server provides data, the client renders the UI. The difference is that Inertia controls routing (one component per route, SPA-style navigation), while this setup works with a CMS that controls page composition. A single page can have multiple independent Vue apps (widgets), and the runtime discovers which ones to mount by scanning the DOM rather than matching routes. Think of it as "Inertia for CMS widgets" — same philosophy, adapted for a world where content editors drag-drop components onto pages.

```
┌─────────────────────────────────────────────────────────────┐
│  Sitefinity MVC Controller                                  │
│  ┌───────────────┐                                          │
│  │ GetModel()    │──► ConfigJson = { heading, items, ... }  │
│  │               │──► IndexContent = "<h2>...</h2>"         │
│  └───────────────┘                                          │
│           │                                                 │
│           ▼                                                 │
│  Razor View (.cshtml) — thin shell                          │
│  ┌─────────────────────────────────────────────────┐        │
│  │ <div data-widget="faq">                         │        │
│  │   <template class="widget-config">              │        │
│  │     {"heading":"FAQ","items":[...]}             │        │
│  │   </template>                                   │        │
│  │ </div>                                          │        │
│  └─────────────────────────────────────────────────┘        │
│           │                                                 │
│           ▼                                                 │
│  Vue 3 Runtime (ES module, code-split)                      │
│  ┌─────────────────────────────────────────────────┐        │
│  │ scanAndMount() finds [data-widget="faq"]        │        │
│  │   → dynamic import('./FaqWidget/index.ts')      │        │
│  │     → mountWidget(el, FaqApp, { serverData })   │        │
│  │       → createApp + errorHandler + mount        │        │
│  └─────────────────────────────────────────────────┘        │
└─────────────────────────────────────────────────────────────┘
```

**Key wins:**
- **Code splitting** — only the widgets on a page are downloaded, not the entire app
- **Design mode** — widgets mount when drag-dropped in Sitefinity's page editor
- **Search indexing** — `IndexContent` gives Sitefinity's Lucene crawler plain HTML to index
- **Cache efficiency** — vendor chunk (Vue + Reka UI) stays cached across deploys; widget chunks bust independently
- **Rollback safety** — one-line toggle in `vite.config.ts` to disable splitting and inline everything
- **Hot Module Replacement (HMR)** — edit a `.vue` file and see it update in the browser instantly, without a full page refresh. This is transformative on a CMS like Sitefinity where a cold page load can take 5-15 seconds (and an app pool restart 30-90 seconds). With HMR, your feedback loop for Vue template and style changes drops to milliseconds.

---

## 2. Prerequisites

| Requirement | Version | Notes |
|-------------|---------|-------|
| Sitefinity CMS | 15.0+ | ASP.NET MVC (not .NET Core Renderer). The guide uses Feather + MVC conventions. |
| .NET Framework | 4.8 | Standard Sitefinity requirement |
| Node.js | 20+ | For Vite, Vue, Tailwind toolchain |
| npm | 10+ | Comes with Node.js 20 (any package manager works; keep one lockfile) |
| C# build tool | Any | Visual Studio 2022+, VS Code with `msbuild`, or a PowerShell build script — whatever builds your `.sln` |

**NuGet packages required in the controls class library project:**

These must be referenced in the C# project where your widget controllers live (not just the web project). In a brand-new Sitefinity controls project, some of these may not be referenced yet.

| Package | Used For | Notes |
|---------|----------|-------|
| `Telerik.Sitefinity.Mvc` | MVC controller base, `[ControllerToolboxItem]` | Usually already referenced in a Sitefinity controls project |
| `Telerik.Sitefinity.Frontend` | `[EnhanceViewEnginesAttribute]`, Feather view resolution | Required for cross-project view lookup |
| `Progress.Sitefinity.Renderer` | `KnownFieldTypes`, `[TableView]`, `[ContentSection]`, `[Choice]` | **Newer package** — may need to be added. Powers the auto-generated widget designer UI. (Note: `[ColorPalette]` is NOT available here — it exists only in the ASP.NET Core renderer packages, verified absent from the MVC assemblies. Use `KnownFieldTypes.Color` for a color picker in MVC.) |
| `ServiceStack.Text` | `JsonSerializer.SerializeToString()` in widget controllers | Bundled with Sitefinity so no NuGet package is needed, but the class-library project needs a DLL reference to the copy in the web project's `bin/` or `packages/` folder. |

---

## 3. Folder Structure

```
SitefinityWeb/                              ← Your Sitefinity web project
├── Mvc/
│   └── Views/
│       ├── Shared/
│       │   └── Vue3.cshtml                 ← Script/CSS loader partial
│       └── Faq/
│           └── Faq.Default.cshtml          ← Widget view (thin shell)
│
├── ResourcePackages/
│   └── MyTheme/                            ← Your theme (replace "MyTheme")
│       ├── package.json
│       ├── tsconfig.json
│       ├── components.json                 ← shadcn-vue config
│       ├── vite.config.ts
│       ├── GridSystem/Templates/           ← tw-grid-*.html page layouts (Section 6)
│       │
│       └── assets/
│           ├── src/
│           │   └── vue3/
│           │       ├── env.d.ts                ← Vue SFC type shim
│           │       ├── lib/
│           │       │   ├── runtime.ts          ← Entry point
│           │       │   ├── widget-registry.ts  ← Mount registry
│           │       │   ├── mount.ts            ← mountWidget(): createApp + error sink
│           │       │   ├── error-reporting.ts  ← reportError() / setErrorReporter()
│           │       │   ├── utils.ts            ← cn() utility
│           │       │   ├── components/
│           │       │   │   └── ui/             ← shadcn-vue components
│           │       │   └── styles/
│           │       │       └── globals.css     ← Tailwind + theme tokens
│           │       │
│           │       └── widgets/
│           │           └── Mvc/Views/
│           │               └── Faq/
│           │                   ├── index.ts        ← Widget entry
│           │                   ├── FaqApp.vue      ← Root component
│           │                   └── types.ts        ← TypeScript interfaces
│           │
│           └── dist/vue3/                  ← Build output (gitignored; see Section 12)
│
SitefinityControls/                         ← Your controls class library
├── Code/Util.cs                            ← Helper utilities
└── Mvc/
    ├── Controllers/Vue3Controller.cs        ← Base controller for Vue 3 widgets
    ├── Controllers/Faq/FaqController.cs    ← Widget controller
    ├── Controllers/DevLogin/DevLoginController.cs ← Dev impersonation
    └── Models/Vue3/Vue3WidgetModel.cs      ← Shared model
```

---

## 4. Theme Package Setup

Create a `ResourcePackages/MyTheme/` folder in your Sitefinity web project (replace `MyTheme` with your theme name — this must match the active theme in Sitefinity's admin under Design > Set active theme).

### package.json, tsconfig.json, env.d.ts

Copy-ready: [`reference/package.json`](reference/package.json), [`reference/tsconfig.json`](reference/tsconfig.json) (theme root) and [`reference/env.d.ts`](reference/env.d.ts) (to `assets/src/vue3/env.d.ts`).

- **`package.json`** — `"type": "module"`. Scripts: `build` (`vite build`), `build:watch`, `dev:hmr` (`vite`), `dev` (`concurrently` runs the HMR server **and** a watch build), and `add` (`npx shadcn-vue@latest add`). Dependencies: `vue ^3.5`, `reka-ui ^2.9` (shadcn-vue's headless layer), `tailwindcss` + `@tailwindcss/vite ^4.2.2`, `@tailwindcss/typography ^0.5.19`, `tw-animate-css ^1.4`, `class-variance-authority ^0.7`, `clsx ^2.1`, `tailwind-merge ^3`, `lucide-vue-next ^1.0`, `@vueuse/core ^14.2`, `axios ^1.7`. Dev: `vite ^8.0`, `@vitejs/plugin-vue ^6.0`, `typescript ^5.6`, `concurrently ^9.2`. **No error-monitoring SDK is listed:** the core path reports errors through a pluggable sink (Section 7) and works with none; add a vendor package only if you wire one in ([Section 17](#17-error-monitoring-optional)).
- **`tsconfig.json`** — `moduleResolution: "bundler"`, `strict`, `jsx: "preserve"`, `isolatedModules`, `types: ["vite/client"]`, and the **`@/*` → `./assets/src/vue3/lib/*`** path alias, which must match the Vite alias (Section 5). Includes `assets/src/vue3/**/*.ts` and `**/*.vue`; excludes `node_modules` and `assets/dist`.
- **`env.d.ts`** — the Vue SFC type shim (`declare module '*.vue'` exporting a `DefineComponent`). Without it, TypeScript doesn't know how to handle `.vue` imports and `import FaqApp from './FaqApp.vue'` will error.

### .gitignore and install

Add `ResourcePackages/MyTheme/assets/dist/` and `ResourcePackages/MyTheme/node_modules/` to your `.gitignore` (the `dist/` folder is regenerated on every build), then run `npm install` in `ResourcePackages/MyTheme`.

---

## 5. Vite 8 Configuration

This is the most critical file. It handles the build, code splitting, and several Sitefinity-specific compatibility issues.

**Full file: [`reference/vite.config.ts`](reference/vite.config.ts)** — copy it to `ResourcePackages/MyTheme/vite.config.ts` and replace `MyTheme`. It defines three small dev-only plugins and the production build:

- **`iisCompatPlugin()`** — IIS blocks colons in URL paths. Vite's Vue plugin uses a virtual module `\0plugin-vue:export-helper`, which becomes `/@id/__x00__plugin-vue:export-helper`. The plugin rewrites the import to `plugin-vue--export-helper` (hyphens instead of the colon) and serves the helper code itself. Gotcha: **Vite 8 (Rolldown) requires `moduleType: 'js'`** on the `load()` result for virtual modules returning JS.
- **`devCorsPlugin()`** — the dev server runs on a different origin (e.g. `localhost:5173`) than the Sitefinity site (e.g. `dev.yourapp.com`); it sets `Access-Control-Allow-Origin: *`, `Access-Control-Allow-Methods: GET, OPTIONS`, and `Access-Control-Allow-Private-Network: true` so the browser can load modules cross-origin during development.
- **`cshtmlReloadPlugin()`** — Vite only watches its own module graph (`.vue`, `.ts`, `.css`). This plugin adds `../../Mvc/Views/**/*.cshtml` to the watcher and sends a `full-reload` when one changes (`server.hot ?? server.ws`), so you don't have to manually refresh after editing Razor views.

All three are enabled only when `mode === 'development'`. The `devCorsPlugin` and `cshtmlReloadPlugin` are reused verbatim by the React guide.

**Key decisions explained:**

| Config | Why |
|--------|-----|
| `appType: 'custom'` | Prevents Vite from generating an `index.html` — Sitefinity serves the HTML |
| `base` (conditional) | `'/'` in development (the dev server serves from its own origin), `'/ResourcePackages/MyTheme/assets/dist/vue3/'` in production. Chunks loaded via `import()` resolve relative to the module URL. The `base` path ensures Vite's modulepreload helper generates correct absolute paths for the deployment directory — without it, preload hints use root-relative paths (`/chunks/...`) |
| `iisCompatPlugin` | IIS rejects URLs containing colons. Vue's internal virtual module `plugin-vue:export-helper` contains a colon — this rewrites it to hyphens |
| `resolve.alias` `'@'` | `assets/src/vue3/lib` — matches the `paths` entry in `tsconfig.json` |
| `define: process.env.NODE_ENV` | Vue 3 requires `process.env.NODE_ENV` for tree-shaking in non-standard build modes (lib/app without an `index.html`). Without this, the Vue runtime includes dev-only code in production builds |
| `css: { postcss: {} }` | Prevents Vite from inheriting a parent `postcss.config.js` if one exists. Tailwind v4 runs as a Vite plugin, not PostCSS |
| `server` | `host: '0.0.0.0'`, `port: 5173`, `strictPort: true` — only used by `npm run dev:hmr` (Section 13) |
| `rolldownOptions.input` | `{ 'vue3-runtime': assets/src/vue3/lib/runtime.ts }`, cast `as any` because Vite's types omit `input` from `rolldownOptions`; Rolldown accepts it at runtime |
| `entryFileNames: '[name].js'` | Entry chunk keeps a stable name (no hash) for the `<script>` tag in `Vue3.cshtml` |
| `chunkFileNames: 'chunks/[name]-[hash].js'` | Dynamic chunks get a content hash for automatic cache busting |
| `assetFileNames: 'vue3-runtime.[ext]'` + `cssCodeSplit: false` | One stable-named CSS file, cache-busted via querystring in `Vue3.cshtml` |
| `codeSplitting.groups` | Separates vendor code (Vue, Reka UI) from app code so vendor chunks stay cached when widget code changes. Groups are evaluated by priority (higher wins); see Section 14. `codeSplitting: false` inlines every dynamic `import()` — zero runtime change |
| `outDir: './assets/dist/vue3'`, `emptyOutDir: true` | Build output location (gitignored) |

---

## 6. Tailwind CSS v4 + shadcn-vue

### globals.css

**Full file: [`reference/globals.css`](reference/globals.css)** — copy to `assets/src/vue3/lib/styles/globals.css`. This is the CSS entry point; Tailwind v4 uses `@import "tailwindcss"` instead of `@tailwind` directives. What it contains, top to bottom:

- `@import "tailwindcss"; @import "tw-animate-css"; @plugin "@tailwindcss/typography";`
- `@custom-variant dark (&:is(.dark *));` — dark mode applies when `.dark` is on `<html>`.
- `@custom-variant designmode (&:is(.sfPageEditor *));` — applies only inside Sitefinity's page editor.
- `@source "../../../../../../../Mvc/Views/**/*.cshtml";` — tells Tailwind to scan Razor views for utility classes. **Adjust the relative path** to your folder structure: it goes from `ResourcePackages/MyTheme/assets/src/vue3/lib/styles/` to `SitefinityWeb/Mvc/Views/`.
- `@theme inline { … }` — the shadcn-vue token bridge: maps CSS custom properties to Tailwind color utilities (`bg-primary` reads `var(--primary)`), plus `--radius` and `--font-sans`, and the chart and sidebar tokens.
- `:root { … }` light tokens and `.dark { … }` dark tokens (shadcn slate palette, `hsl(...)` values).
- `@layer base` — `* { @apply border-border outline-ring/50; }` and `body { @apply bg-background text-foreground; }`.
- **Design-mode skeleton loader** — when a widget is drag-dropped in Sitefinity's page editor, the `.rdContent` element is briefly empty while the server renders the `.cshtml`. `.sfPageEditor .rdContent:empty` shows an animated 120px skeleton (three grey bars, `skeleton-pulse` keyframes) with a "Loading widget…" caption during that fetch.

### components.json (shadcn-vue config)

Copy-ready: [`reference/components.json`](reference/components.json) — `style: "default"`, `typescript: true`, `tailwind.css` pointing at `assets/src/vue3/lib/styles/globals.css`, `baseColor: "slate"`, `cssVariables: true`, aliases `components: "@/components"` and `utils: "@/utils"`.

> **Note:** Its `tailwind.config` path (`../../tailwind.config.js`) points to a file that doesn't exist — Tailwind v4 uses its Vite plugin, not a config file. The shadcn-vue CLI still reads this path for its own scaffolding but it doesn't affect your build. If the CLI complains, create an empty `tailwind.config.js` at that path: `export default {}`

### utils.ts

Create `assets/src/vue3/lib/utils.ts`:

```typescript
import { type ClassValue, clsx } from 'clsx'
import { twMerge } from 'tailwind-merge'

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}
```

### Install your first shadcn-vue components

```bash
npx shadcn-vue@latest add accordion card button
```

> **Tailwind v4 fix:** After installing any shadcn-vue component, check for bare CSS variable syntax that Tailwind v4 doesn't support:
> - Change `w-[--sidebar-width]` to `w-(--sidebar-width)` (parentheses, not brackets)
> - Change `has-[[data-state=open]]` to `has-data-[state=open]`

### Container Queries

Tailwind CSS v4 supports `@container` queries natively — no plugin required. In a CMS, widgets get dropped into sidebars and grid columns, so viewport breakpoints (`sm:`, `md:`, `lg:`) don't work — they respond to browser width, not widget width. Use container queries instead:

1. Add `class="@container"` to the widget's root element
2. Use `@sm:`, `@md:`, `@lg:`, `@xl:` instead of `sm:`, `md:`, `lg:`, `xl:`

```html
<!-- Viewport queries — breaks in sidebars (300px wide but browser says "lg") -->
<div class="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">

<!-- Container queries — adapts to actual widget width -->
<section class="@container">
  <div class="grid grid-cols-1 @md:grid-cols-2 @lg:grid-cols-3 gap-4">
```

Custom breakpoints work too: `@[960px]:grid-cols-4` fires when the container itself is 960px+.

### Page Layout Grid Templates

Sitefinity lets content editors choose column layouts when building pages. These layout templates live in `ResourcePackages/MyTheme/GridSystem/Templates/` and define the HTML structure for each column arrangement. The editor sees these as options in the page layout toolbar.

**Legacy templates** use Bootstrap 3's 12-column grid with viewport breakpoints:

```html
<!-- grid-6+6.html — Bootstrap (legacy) -->
<div class="row" data-sf-element="Row">
    <div class="sf_colsIn col-md-6" data-sf-element="Column 1"
         data-placeholder-label="Column 1">
    </div>
    <div class="sf_colsIn col-md-6" data-sf-element="Column 2"
         data-placeholder-label="Column 2">
    </div>
</div>
```

**Tailwind grid templates** replace Bootstrap with CSS Grid + container queries. Name them with a `tw-` prefix so both sets coexist during migration. Every multi-column template has the same shape as [`tw-grid-6+6.html`](reference/GridSystem/Templates/tw-grid-6+6.html): an outer `<div class="@container" data-sf-element="Row">`, an inner `grid grid-cols-1 @xl:grid-cols-2 gap-4` (breakpoints vary per template, see the table below), and one `<div class="sf_colsIn @container min-w-0" data-sf-element="Column N" data-placeholder-label="…">` per column.

**Key design decisions in the Tailwind grid templates:**

1. **`@container` on the row AND each column** — the row container lets column counts respond to available width. The column containers let *widgets inside* each column respond to their own width. This is the cascade that makes everything work.
2. **`min-w-0` on every column** — prevents grid children from overflowing their track when content (images, tables, code blocks) is wider than the column. A common CSS Grid gotcha.
3. **`sf_colsIn` class is required** — Sitefinity uses this class to identify droppable content areas in the page editor.
4. **`data-sf-element` and `data-placeholder-label`** — Sitefinity uses these for the element breadcrumb and the placeholder text shown in empty columns during editing.

**All templates, copy-ready:** [`reference/GridSystem/Templates/`](reference/GridSystem/Templates/) — drop the folder's files into `ResourcePackages/MyTheme/GridSystem/Templates/`.

| File | Layout | Breakpoint strategy | Mobile | Medium | Large |
|------|--------|-------------------|--------|--------|-------|
| [`tw-grid-12.html`](reference/GridSystem/Templates/tw-grid-12.html) | Full width (single column, no row container needed) | None | 1 col | 1 col | 1 col |
| [`tw-grid-6+6.html`](reference/GridSystem/Templates/tw-grid-6+6.html) | Equal halves | `@xl:grid-cols-2` | 1 col stacked | 2 cols | 2 cols |
| [`tw-grid-8+4.html`](reference/GridSystem/Templates/tw-grid-8+4.html) / [`4+8`](reference/GridSystem/Templates/tw-grid-4+8.html) | Content + sidebar (2:1) / sidebar + content (1:2) | `@3xl:grid-cols-[2fr_1fr]` / `[1fr_2fr]` | 1 col stacked | 1 col stacked | 2 cols (weighted) |
| [`tw-grid-9+3.html`](reference/GridSystem/Templates/tw-grid-9+3.html) / [`3+9`](reference/GridSystem/Templates/tw-grid-3+9.html) | Wide content + narrow sidebar (3:1) / reverse (1:3) | `@3xl:grid-cols-[3fr_1fr]` / `[1fr_3fr]` | 1 col stacked | 1 col stacked | 2 cols (weighted) |
| [`tw-grid-4+4+4.html`](reference/GridSystem/Templates/tw-grid-4+4+4.html) | Three equal columns | `@xl:2 → @3xl:3` | 1 col | 2 cols | 3 cols |
| [`tw-grid-3+6+3.html`](reference/GridSystem/Templates/tw-grid-3+6+3.html) | Center-weighted three columns (1:2:1) | `@xl:2 → @3xl:[1fr_2fr_1fr]` | 1 col | 2 cols | 3 cols (weighted) |
| [`tw-grid-3+3+3+3.html`](reference/GridSystem/Templates/tw-grid-3+3+3+3.html) | Four equal columns | `@xl:2 → @4xl:4` | 1 col | 2 cols | 4 cols |
| [`tw-grid-8+center.html`](reference/GridSystem/Templates/tw-grid-8+center.html) | Centered content (max-width constrained) | None (always 1 col) | `max-w-4xl` centered | same | same |

The two-column layouts (`8+4`, `4+8`, `9+3`, `3+9`) use `@3xl` (a wider breakpoint) because content+sidebar layouts need enough room for both columns to be readable. Equal-split layouts (`6+6`) can break earlier at `@xl`.

**Additional layout wrappers** (not grid templates, but available alongside them): [`card.html`](reference/GridSystem/Templates/card.html) — a shadcn-vue Card wrapper (`data-slot="card"`, `rounded-xl border bg-card … shadow-sm overflow-visible`) for elevated content, whose inner `sf_colsIn` area is labelled "Card"; and [`well.html`](reference/GridSystem/Templates/well.html) — an inset/recessed content area (still on the Bootstrap `row`/`col-md-12` markup).

---

## 7. Widget Infrastructure

These files are the backbone of the Vue 3 integration. You write them once and every widget reuses them.

### widget-registry.ts and runtime.ts

Copy-ready: [`reference/lib/widget-registry.ts`](reference/lib/widget-registry.ts) and [`reference/lib/runtime.ts`](reference/lib/runtime.ts) (to `assets/src/vue3/lib/`).

**`widget-registry.ts`** enables Vue 3 widgets to mount after XHR injection in Sitefinity design mode. Each widget calls `registerWidget(mountFn)` instead of manually wiring `DOMContentLoaded`. The registry runs the mount function immediately (or on `DOMContentLoaded` if still loading), and stores it so `mountAllWidgets()` — called by the design-mode MutationObserver — can re-trigger all mounts when new widget elements appear in the DOM.

**`runtime.ts`** is the entry point that Vite builds. It imports `./styles/globals.css`, then:

- **`widgetMap`** maps CSS selectors to dynamic imports (`'[data-widget="faq"]': () => import('../widgets/Mvc/Views/Faq')`). When `scanAndMount()` finds a matching element in the DOM, it loads only that widget's chunk. Add new widgets here as you build them.
- **`scanAndMount()`** tracks loaded selectors in a `Set` to avoid duplicate imports. On a failed chunk load it removes the selector from the set (so the next scan retries), logs, and calls **`reportError(err, { context: 'vue3-runtime:chunk-load', selector })`** — a caught rejection never reaches `window.onunhandledrejection`, and a chunk that 404s after a bad deploy is a whole widget that silently never renders.
- **The design-mode watcher.** When Sitefinity's page editor injects a widget via XHR, the DOM changes but no page navigation occurs. Only when `.sfPageEditor` (the body class Sitefinity adds in edit mode) is present, a `MutationObserver` on `document.body` (`childList` + `subtree`) runs `scanAndMount()` (load chunks for NEW widget types) then `mountAllWidgets()` (mount new instances of EXISTING types). It is debounced to one scan per `requestAnimationFrame`, because Sitefinity's editor fires many rapid DOM mutations (tooltips, selection chrome, panels).
- Both the initial scan and the watcher start on `DOMContentLoaded`, or immediately if the document has already loaded.

### mount.ts and error-reporting.ts (the error sink)

**Vue 3 swallows widget errors.** Exceptions thrown inside `render`, `mounted`, `updated`, `watch`, `computed`, and other reactive boundaries are routed to `app.config.errorHandler` and NEVER reach `window.onerror` — so any monitoring product's (or APM's) default browser auto-capture sees nothing. Every Vue widget error on your site is invisible until you wire the per-app handler.

So no widget calls `createApp` directly. Every widget mounts through `mountWidget()`, which installs one `app.config.errorHandler` that forwards to a single `reportError` sink. With no reporter configured, the sink just logs to the console; a monitoring product plugs in with one `setErrorReporter(...)` call ([Section 17](#17-error-monitoring-optional)). The core path imports no vendor.

`assets/src/vue3/lib/error-reporting.ts`:

```typescript
export type ErrorContext = Record<string, string | number | boolean | null | undefined>
export type ErrorReporter = (err: unknown, context?: ErrorContext) => void

let reporter: ErrorReporter | null = null

/** Call once at startup (from the runtime, or from an optional monitoring module) to forward errors somewhere. */
export function setErrorReporter(fn: ErrorReporter | null) { reporter = fn }

/** Every error the Vue layer catches goes through here. With no reporter set it just logs. */
export function reportError(err: unknown, context?: ErrorContext) {
  console.error('[Vue3]', context ?? '', err)
  reporter?.(err, context)
}
```

`assets/src/vue3/lib/mount.ts`:

```typescript
import { createApp, type App, type Component } from 'vue'
import { reportError } from './error-reporting'

/** createApp + error sink + mount. Every widget's index.ts calls this instead of createApp. */
export function mountWidget(
  el: HTMLElement,
  rootComponent: Component,
  rootProps?: Record<string, unknown>,
  widget = el.dataset.widget ?? 'unknown',
): App {
  const app = createApp(rootComponent, rootProps)
  // Vue passes the component instance and where the error happened (render function, mounted
  // hook, watcher callback, ...). Production builds pass a short error-reference code instead.
  app.config.errorHandler = (err, instance, info) => {
    reportError(err, {
      widget,
      component: instance?.$options.name ?? 'anonymous',
      lifecycle: info,
    })
  }
  app.mount(el)
  return app
}
```

Coverage rules: `app.config.errorHandler` catches what Vue routes to it — render, lifecycle hooks, watchers, computed, and template event handlers. Code that runs outside Vue's call stack (a raw `setTimeout` callback, a hand-added `addEventListener`) surfaces through `window.onerror` / `unhandledrejection` instead — which every monitoring SDK already hooks, or which you hook yourself once in the runtime (`window.addEventListener('error', e => reportError(e.error))`, same for `unhandledrejection`). Imperative code outside any app (the chunk loader in `runtime.ts`) calls `reportError` directly.

Do NOT also install your own `app.config.errorHandler` in widget code — `mountWidget` owns that slot; centralize any custom behavior in `mount.ts` (or in the reporter) so every widget gets it.

### Vue3Controller.cs (Base Controller)

**Full file: [`reference/server/Vue3Controller.cs`](reference/server/Vue3Controller.cs)** — create in your controls project at `Mvc/Controllers/Vue3Controller.cs`. The base controller for all Vue 3 widgets that use the data-island pattern:

- `Index()` builds the model via the abstract `GetModel()`. During normal rendering it returns `View(this.TemplateName, model)` (ConfigJson in the island). During Sitefinity's Lucene index crawl (`Util.IsIndexingMode`) it returns `Content(model.IndexContent ?? string.Empty)` as plain HTML, so the search indexer can find content without executing JavaScript.
- `HandleUnknownAction` does the same two-way branch for requests routed to an action the controller doesn't define, executing the result directly against `ControllerContext`.
- Implements `ICustomWidgetVisualization` so Sitefinity shows a "Click to add content" placeholder when the widget has no content: `IsEmpty` (virtual, default `false`; override in list-based controllers) and `EmptyLinkText` (`"Click to add content"`). Both, and the abstract `TemplateName`, are `[Browsable(false)]` so they stay out of the designer.

### Vue3WidgetModel.cs

**Full file: [`reference/server/Vue3WidgetModel.cs`](reference/server/Vue3WidgetModel.cs)** — create at `Mvc/Models/Vue3/Vue3WidgetModel.cs`. Two string properties: `ConfigJson` (JSON-serialized widget configuration, rendered into a data island in the `.cshtml` view for Vue to parse client-side) and `IndexContent` (plain HTML for Sitefinity's Lucene search indexer, rendered server-side only when `Util.IsIndexingMode` is true).

### Util.cs (Helper Utilities)

**Full file: [`reference/server/Util.cs`](reference/server/Util.cs)** — create at `Code/Util.cs`. The minimum helpers needed by the Vue 3 infrastructure:

| Member | What it does |
|--------|--------------|
| `IsDev` | True when running on the dev/staging environment, by a hostname check (`Request.Url.Host.Contains("dev.yourapp.com")` via `SystemManager.CurrentHttpContext`). Gates the dev login controller and the Vite dev server. **Adjust the hostname check to match your dev domain.** |
| `IsIndexingMode` | True when Sitefinity's Lucene search indexer is rendering the page. The indexer sets `"IsInIndexMode"` in `Page.Items` before rendering, so it reads `(CurrentHandler as System.Web.UI.Page)?.Items["IsInIndexMode"] != null`. |
| `FileHash(virtualPath)` | 8-character lowercase MD5 content hash for cache busting (`HostingEnvironment.MapPath("~" + virtualPath)`). Returns the fallback `"1"` if the file doesn't exist or anything throws. For production, consider caching the result keyed by (virtualPath + lastWriteTimeUtc) so you're not re-hashing on every request — `HttpRuntime.Cache` or a `ConcurrentDictionary` both work well. |

---

## 8. Loading Vue 3 on Pages

### Vue3.cshtml (Script Loader Partial)

**Full file: [`reference/server/Vue3.cshtml`](reference/server/Vue3.cshtml)** — create at `Mvc/Views/Shared/Vue3.cshtml`. How it decides what to emit:

- **Guard** — the `HttpContext.Current.Items["__vue3_partial_rendered"]` key prevents double-rendering if multiple widgets include this partial.
- **Force production** via the `?vite=prod` querystring or the `vite_prod` session variable (set by the dev login with `&env=prod`, Section 11 — it dies with the server session, not browser quirks).
- **`useVite = Util.IsDev && !SystemManager.IsDesignMode && !forceProd`.** The page editor always gets the production bundle.
- **Dev mode** emits `<script type="module" crossorigin>` tags for `https://localhost:5173/@@vite/client` and `https://localhost:5173/assets/src/vue3/lib/runtime.ts` (`@@` is Razor's escaped literal `@`; replace the hostname with your dev setup — Section 13).
- **Production** emits `<script type="module" src="/ResourcePackages/MyTheme/assets/dist/vue3/vue3-runtime.js?v=@(Util.FileHash(jsPath))">` and registers `vue3-runtime.css?v={hash}` with `@Html.StyleSheet(…, "head")`. It must be an ES module — that is what enables dynamic `import()` for chunk loading. Module scripts are deferred by default, so execution order is the same as placing a classic `<script>` at end of body.

### Include in Your Layout

In your Sitefinity layout `.cshtml` (e.g., `Mvc/Views/Layouts/default.cshtml`), add the partial at the end of the `<body>`:

```razor
<head> @Html.Section("head") </head>   @* Sitefinity head sections *@
<body>
    @Html.SfPlaceHolder("Body")        @* Page content *@
    @Html.Section("scripts")           @* Sitefinity script sections *@
    @Html.Partial("Vue3")              @* Vue 3 runtime — must be AFTER all Sitefinity sections *@
</body>
```

The `<script type="module">` is deferred by default — it executes after DOM parsing, in document order. This is equivalent to placing a classic script at the end of `<body>`.

---

## 9. Your First Widget — FAQ

A complete FAQ widget from controller to Vue component. All five files are in [`reference/faq-widget/`](reference/faq-widget/):

| File | Install at | Role |
|------|-----------|------|
| [`FaqController.cs`](reference/faq-widget/FaqController.cs) | Controls project `Mvc/Controllers/Faq/FaqController.cs` | `FaqItem` sub-item model + `FaqController : Vue3Controller` |
| [`Faq.Default.cshtml`](reference/faq-widget/Faq.Default.cshtml) | Web project `Mvc/Views/Faq/Faq.Default.cshtml` | The thin-shell view |
| [`index.ts`](reference/faq-widget/index.ts) | `assets/src/vue3/widgets/Mvc/Views/Faq/index.ts` | Widget entry: finds hosts, parses the island, calls `mountWidget` |
| [`types.ts`](reference/faq-widget/types.ts) | `assets/src/vue3/widgets/Mvc/Views/Faq/types.ts` | `FaqItem` / `FaqConfig` interfaces — the C#-to-Vue contract |
| [`FaqApp.vue`](reference/faq-widget/FaqApp.vue) | `assets/src/vue3/widgets/Mvc/Views/Faq/FaqApp.vue` | Root component (shadcn-vue `Accordion`) |

### FaqController.cs

`GetModel()` builds `IndexContent` (`<h2>` heading, then `<h3>` question + answer HTML per FAQ) and serializes `{ heading, description, faqs: [{ question, answer }] }` with `ServiceStack.Text.JsonSerializer.SerializeToString` — the anonymous object gives camelCase keys by construction. `TemplateName => "Faq.Default"`. Properties: `Heading`, `Description` (`KnownFieldTypes.TextArea`), and `Faqs` (each `FaqItem` has a `Question` and an HTML `Answer` with `[ContentSection(1)]` + `KnownFieldTypes.Html`).

**Key things to note:**

- `[ControllerToolboxItem]` registers the widget in Sitefinity's widget toolbox. Its `CssClass = "sfListitemsIcn sfMvcIcn"` puts the specific icon first, then `sfMvcIcn` (the blue MVC badge); `sfMvcIcn` alone = blank tile
- `[EnhanceViewEnginesAttribute]` enables Feather's view resolution (finds views across projects)
- `[PropertyPersistence(PersistAsJson = true)]` is **mandatory** on `IList<>` properties containing complex objects — without it, Sitefinity's default serialization breaks nested types
- `[TableView(Reorderable = true)]` gives the content editor a drag-to-reorder list UI
- `IsEmpty` (`Faqs == null || Faqs.Count == 0`) enables the "Click to add content" placeholder in design mode
- `ServiceStack.Text.JsonSerializer` is bundled with Sitefinity so no NuGet package is needed, but the class-library project needs a DLL reference to the copy in the web project's `bin/` or `packages/` folder

### Faq.Default.cshtml

```razor
@model YourApp.Controls.Mvc.Models.Vue3.Vue3WidgetModel

<div data-widget="faq">
    <template class="widget-config">@Html.Raw(Model.ConfigJson)</template>
</div>
```

That's the entire Razor view. The `data-widget="faq"` attribute is what `runtime.ts` uses to find this widget in the DOM and load its chunk. The `<template>` tag holds the JSON config — it's not rendered visually by the browser.

> **Alternative island:** `<script type="application/json" class="widget-config">@Html.Raw(Model.ConfigJson)</script>` works too — a JSON script block is inert and survives HTML processing that can occasionally interfere with `<template>` content. The `index.ts` selector accepts both styles, so pick per view.

### index.ts (Widget Entry Point)

The mount contract every widget follows (full file: [`reference/faq-widget/index.ts`](reference/faq-widget/index.ts)):

```typescript
import { mountWidget } from '@/mount'
import { registerWidget } from '@/widget-registry'
import FaqApp from './FaqApp.vue'

function mount() {
  document.querySelectorAll<HTMLElement>('[data-widget="faq"]').forEach(el => {
    if (el.dataset.vueMounted) return        // double-mount guard (design mode re-runs every mount)
    el.dataset.vueMounted = 'true'

    const configEl = el.querySelector('template.widget-config, script.widget-config')
    let config = {}
    try { config = JSON.parse(configEl?.innerHTML || '{}') }
    catch (e) { console.error('[FAQ] Failed to parse widget config:', e) }

    mountWidget(el, FaqApp, { serverData: config })
  })
}

registerWidget(mount)
```

### types.ts and FaqApp.vue

`types.ts` mirrors the controller's anonymous config object (`FaqConfig { heading; description; faqs: FaqItem[] }`). `FaqApp.vue` is a `<script setup lang="ts">` component with `defineOptions({ name: 'FaqWidget' })` (a stable name for DevTools and the error sink's `component` field) and `defineProps<{ serverData: FaqConfig }>()`. Its root is `<section class="@container">` (container queries, Section 6), it renders the heading/description conditionally, and each FAQ is an `AccordionItem` from `@/components/ui/accordion` whose answer goes through `v-html` inside a `prose` div (the answer is editor-authored HTML from the `KnownFieldTypes.Html` field). Structural elements carry `data-testid` attributes (`faq-section`, `faq-heading`, `faq-description`, `faq-item`, `faq-question`, `faq-answer`) so end-to-end tests don't depend on markup details.

**Now add it to the widget map in `runtime.ts`** (`'[data-widget="faq"]': () => import('../widgets/Mvc/Views/Faq')` — already there in the reference runtime). Build and drop it onto a page in Sitefinity's page editor. It should show "Click to add content" until you add FAQ items.

> **HMR tip:** If you're running `npm run dev:hmr` (see Section 13), you can now edit `FaqApp.vue` — change a class, tweak the heading markup, add a new element — and see the change reflected in the browser within milliseconds, without a page refresh. On a CMS like Sitefinity where a full page load takes 5-15 seconds, this makes iterating on widget templates dramatically faster. You don't need to rebuild, restart IIS, or wait for the app pool to recycle. Just save and see.

---

## 10. Adding More Widgets

The pattern is always the same:

1. **Create the controller** extending `Vue3Controller` — serialize config to JSON, build `IndexContent` for search
2. **Create the `.cshtml` view** — `<div data-widget="your-widget">` + `<template class="widget-config">`
3. **Create the Vue entry** (`index.ts`) — `querySelectorAll` + `mountWidget` + `registerWidget(mount)`
4. **Create the Vue component** (`YourWidgetApp.vue`) — receives `serverData` prop
5. **Add to `widgetMap`** in `runtime.ts`

Each new widget automatically gets its own chunk. Pages that don't use it never download its code. And with HMR running (Section 13), changes to any widget's `.vue` files appear instantly in the browser — no waiting for Sitefinity to reload.

```typescript
// runtime.ts — just add one line per widget. Each import() boundary = one chunk in the build output.
const widgetMap: Record<string, () => Promise<any>> = {
  '[data-widget="faq"]':  () => import('../widgets/Mvc/Views/Faq'),
  '[data-widget="hero"]': () => import('../widgets/Mvc/Views/Hero'),
  '#admin-tool-root':     () => import('../widgets/Mvc/Views/AdminTool'),
}
```

Keys are ANY CSS selector — data attributes are the convention, but an id selector works fine for one-off admin tools.

**Always-on code should NOT go through the widgetMap.** Anything every page needs (a layout shell, a global nav enhancement) gains nothing from lazy loading — `import` it statically at the top of `runtime.ts` instead, so it ships in the entry chunk and runs immediately:

```typescript
// runtime.ts — eager, not lazy: every page renders the sidebar shell
import '../widgets/layout/sidebar-layout'
```

---

## 11. Dev Impersonation Controller

When developing against Sitefinity, you often need to test pages as different users without going through your full SSO/login flow every time. This widget controller impersonates a Sitefinity user by username on dev environments. **It is gated behind `Util.IsDev`** — it does nothing in production.

### The pattern

The core of Sitefinity impersonation is three API calls:

```csharp
UserManager userManager = UserManager.GetManager();
using (new ElevatedModeRegion(userManager))
{
    User user = userManager.GetUser(username);
    SecurityManager.AuthenticateUser(null, username, true, out user);
}
```

`ElevatedModeRegion` bypasses permission checks (you're not logged in yet). `AuthenticateUser` with `persistent: true` creates a Sitefinity session cookie. After this call, `ClaimsManager.GetCurrentIdentity()` returns the impersonated user for the rest of the request — and subsequent requests use the session cookie.

### DevLoginController.cs

**Full files: [`reference/dev-login/DevLoginController.cs`](reference/dev-login/DevLoginController.cs)** (controls project, `Mvc/Controllers/DevLogin/DevLoginController.cs`) and **[`reference/dev-login/Default.cshtml`](reference/dev-login/Default.cshtml)** (web project, `Mvc/Views/DevLogin/Default.cshtml` — a one-line "only works on dev environments" notice).

Setup: create a Sitefinity page (e.g. at path `/dev/login`), drop this widget on it, and publish. What the controller does:

- Toolbox entry `DevLogin_MVC` / "Dev Login" in a "Developer" section (`CssClass = "sfLoginIcn sfMvcIcn"`), and `[IndexRenderMode(IndexRenderModes.NoOutput)]` so the search indexer never renders it.
- `Index(string user, string returnUrl)`: in design mode or when `!Util.IsDev` it returns the blank `Default` view; a missing `?user=` returns `"Missing ?user= parameter"`; an unknown user returns `"User '{user}' not found in Sitefinity"`; otherwise it runs the three-call pattern above.
- **`env=prod`** sets the server-side `Session["vite_prod"] = "1"` that `Vue3.cshtml` reads to serve the production build instead of the Vite dev server. Without `env=prod`, the variable is cleared (`Session.Remove("vite_prod")`) so HMR mode is restored.
- Redirects to `returnUrl`, or `/` when empty.

### Usage

```
https://dev.yourapp.com/dev/login?user=admin@example.com&returnurl=/dashboard
https://dev.yourapp.com/dev/login?user=editor@example.com&returnurl=/content
https://dev.yourapp.com/dev/login?user=admin@example.com&env=prod&returnurl=/dashboard
```

You can extend this with a `role` parameter that maps to predefined test accounts, IP allowlisting for CI runners, or whatever your project needs. The reference file is the minimal working version — the Sitefinity auth calls are the part that's hard to figure out from the docs.

---

## 12. Build and Verify

```bash
cd ResourcePackages/MyTheme
npm run build
```

### Expected output

```
assets/dist/vue3/
├── vue3-runtime.js              ← Entry (imports + scanner)
├── vue3-runtime.css             ← All CSS (single file)
└── chunks/
    ├── vendor-vue-a1b2c3.js     ← Vue 3 + Reka UI (~45 KB gzip)
    ├── shadcn-ui-d4e5f6.js      ← shadcn-vue components
    ├── Faq-7g8h9i.js            ← FAQ widget chunk
    └── common-j0k1l2.js         ← Shared code (if 2+ widgets share modules)
```

### Verify in the browser

Navigate to a page with the FAQ widget and open DevTools > Network. You should see `vue3-runtime.js` (entry), `vendor-vue-*.js` (Vue core) and `Faq-*.js` (FAQ widget chunk) — and you should **not** see chunks for widgets that aren't on the page.

### Verify design mode

Open the page in Sitefinity's page editor and drag the "FAQ" widget onto the page. It should show "Click to add content" (because `IsEmpty` is true). Edit the widget, add FAQ items, save — the widget should render immediately without a page refresh.

---

## 13. Vite Dev Server with HMR

> **This is arguably the single biggest developer experience win of this entire stack.** Sitefinity pages take 5-15 seconds to load, and an app pool restart after a C# build takes 30-90 seconds. Without HMR, every CSS tweak or template change means waiting through that cycle. With HMR, Vue template and style changes appear in the browser in milliseconds — the page stays loaded, component state is preserved, and you never wait for IIS. If you only set up one "nice to have" from this guide, make it this.

### How it works

1. Sitefinity serves the HTML page (with widget mount points)
2. `Vue3.cshtml` detects dev mode and points `<script type="module">` at the Vite dev server
3. Vite serves the Vue/TypeScript source directly (no build step)
4. Changes to `.vue` files trigger HMR updates via WebSocket
5. Changes to `.cshtml` files trigger a full page reload (via the `cshtmlReloadPlugin`)

### Setup

**Option A: Same machine — localhost (simplest)**

If both Sitefinity (IIS) and your browser run on the same Windows machine, no extra config is needed. The `Vue3.cshtml` dev block already points at `https://localhost:5173`. Just run `npm run dev:hmr` and you're done.

**Option B: Custom dev domain (same machine)**

If your dev site uses a custom hostname (e.g., `dev.yourapp.com` in your hosts file), you need:

1. A hostname for the Vite server that the browser can reach (e.g., `vite.yourapp.com` → `127.0.0.1`)
2. An SSL certificate for that hostname (browsers block mixed HTTP/HTTPS content)
3. Update `vite.config.ts` server section and `Vue3.cshtml` dev URLs to match

**Option C: Cross-machine / VM setup (e.g., macOS host + Windows VM)**

This applies if you run IIS/Sitefinity inside a VM (Parallels, VMware, Hyper-V) or on a remote machine, but browse from the host OS. The browser and the Vite dev server are on different machines (or different OS layers), so `localhost` doesn't resolve to the same place.

You need:
1. A hostname for the Vite server that resolves to the VM's IP from the host browser (e.g., `vite.yourapp.com` → VM's IP in the host's `/etc/hosts`)
2. An SSL cert trusted by the host browser for that hostname (self-signed is fine for dev)
3. `host: '0.0.0.0'` so Vite binds to all interfaces (not just loopback)
4. Explicit `hmr.host` so the WebSocket connects to the right place

```typescript
import { readFileSync, existsSync } from 'node:fs'

// Self-signed cert for the Vite dev hostname
const certPath = resolve(import.meta.dirname, 'vite-dev.crt')
const keyPath = resolve(import.meta.dirname, 'vite-dev.key')
const devHttps = existsSync(certPath) && existsSync(keyPath)
  ? { cert: readFileSync(certPath), key: readFileSync(keyPath) }
  : undefined

// In defineConfig:
server: {
  host: '0.0.0.0',        // Bind to all interfaces (reachable from host OS)
  port: 5173,
  strictPort: true,
  https: devHttps,
  hmr: {
    protocol: 'wss',
    host: 'vite.yourapp.com',  // Hostname the HOST browser connects to
    port: 5173
  }
}
```

5. Update the Vite dev URLs in `Vue3.cshtml` to use `vite.yourapp.com:5173` instead of `localhost:5173`

> **Why this exists:** This setup was originally built on a macOS machine running IIS/Sitefinity inside Parallels (Windows VM). The browser lives on macOS, IIS lives in Windows, and Vite runs in Windows alongside IIS. `localhost:5173` from macOS Safari hits nothing — you need a resolvable hostname that crosses the VM boundary. If you run everything on one Windows machine, Option A or B is all you need.

### Running

```bash
npm run dev:hmr      # Terminal 1: Vite dev server (HMR)
npm run build:watch  # Terminal 2: watch build (for production testing; the page editor always uses dist/)
npm run dev          # or both at once
```

---

## 14. Code Splitting Deep Dive

### How Rolldown's code splitting works

Vite 8 uses **Rolldown** (a Rust-based bundler) instead of Rollup. When it encounters a dynamic `import()`, it creates a **chunk boundary** — the imported module and its dependencies become a separate file.

```typescript
// This import() tells Rolldown: "put the FAQ widget in its own chunk"
'[data-widget="faq"]': () => import('../widgets/Mvc/Views/Faq')
```

The `codeSplitting.groups` configuration in [`vite.config.ts`](reference/vite.config.ts) then extracts shared dependencies. Groups are evaluated by priority (higher wins); each extracts matching modules into a shared chunk so they're downloaded once and cached across pages:

| Group | Rule | What it catches | Why it's separate |
|-------|------|-----------------|-------------------|
| `vendor-vue` | `test: /node_modules[\\/](vue\|@vue\|reka-ui)/`, priority 20 | `vue`, `@vue/*`, `reka-ui` | Rarely changes — stays cached for weeks |
| `shadcn-ui` | `test: /[\\/]components[\\/]ui[\\/]/`, priority 15 | `components/ui/*` | Changes occasionally — cached between widget updates |
| `common` | `minShareCount: 2, minSize: 10000`, priority 5 | Code shared by 2+ widgets | Prevents duplication across widget chunks |

### The toggle

To disable code splitting and inline everything into a single file:

```typescript
// vite.config.ts → build.rolldownOptions.output
codeSplitting: false  // One line. All import() calls are inlined.
```

With `codeSplitting: false`:
- Output is a single `vue3-runtime.js` containing everything
- No `chunks/` directory
- `scanAndMount()` still runs — `import()` resolves synchronously since the code is already in memory
- **Zero runtime behavior change** — this is your rollback switch

### Cache busting

| File | Cache strategy |
|------|---------------|
| `vue3-runtime.js` | Stable filename + `?v={hash}` querystring via `Util.FileHash()` |
| `vue3-runtime.css` | Same — stable name + querystring hash |
| `chunks/*.js` | Content hash in the filename (e.g., `Faq-7g8h9i.js`) |

When you change a widget's code → its chunk gets a new hash → the entry file's `import()` URL changes → the entry file's content hash changes → `Util.FileHash()` returns a new value → browsers download the new entry → which references the new chunk.

---

## 15. IIS Considerations

### MIME types

IIS needs to serve `.js` files with `application/javascript`. This is usually configured by default, but verify in your `web.config`:

```xml
<system.webServer>
  <staticContent>
    <remove fileExtension=".js" />
    <mimeMap fileExtension=".js" mimeType="application/javascript" />
  </staticContent>
</system.webServer>
```

### Chunk filenames

Rolldown generates clean filenames using `[a-zA-Z0-9-]` plus a hash. No colons, no special characters. IIS's 260-character path limit is not a concern — chunk names are short.

### CORS

Chunks are loaded from the same origin as the entry script (e.g., `yourapp.com/ResourcePackages/MyTheme/assets/dist/vue3/chunks/...`). No CORS headers needed in production. The `devCorsPlugin` is only for the dev server.

### After disabling code splitting (rollback)

If you toggle `codeSplitting: false` and rebuild, **delete the `chunks/` directory from the server**. IIS will happily serve stale chunk files if they're left behind, which can confuse browsers that cached the old entry file.

---

## 16. Troubleshooting

| Symptom | Likely Cause | Fix |
|---------|-------------|-----|
| **Blank page, no widgets** | Entry file not loading | Check Network tab for 404 on `vue3-runtime.js`. Verify the path in `Vue3.cshtml` matches the actual file. |
| **Widget chunks 404** | `chunks/` directory not deployed | Ensure the build output including `chunks/` is deployed to the server. |
| **`Failed to fetch dynamically imported module`** | Wrong `base` path in vite.config.ts | The `base` must match the deployment path. Check the import URL in the error message. |
| **Widgets don't mount in design mode** | MutationObserver not detecting new elements | Verify `.sfPageEditor` class exists on the body in edit mode. Check browser console for errors. |
| **Double-mounting (widgets render twice)** | Missing `data-vueMounted` guard | The `index.ts` mount function should check `el.dataset.vueMounted` before creating an app. |
| **`import declarations may only appear at top level`** | Browser loading ESM as classic script | The `<script>` tag needs `type="module"`. Check that `Vue3.cshtml` rendered correctly. Hard refresh. |
| **IIS 403/404 on chunks** | IIS request filtering or missing MIME type | Check `web.config` staticContent. Verify `.js` MIME mapping exists. |
| **Stale CSS/JS after deploy** | Browser cache | `Util.FileHash()` should return a new hash. Hard refresh or clear cache. |
| **`IsEmpty` placeholder never shows** | `[DefaultValue]` on a property checked by `IsEmpty` | Sitefinity's `[DefaultValue]` populates the property before the controller runs. Remove `[DefaultValue]` from content properties used in the `IsEmpty` check. |
| **Widget errors never reach your monitoring** | A widget calls `createApp` directly, or overwrites `app.config.errorHandler` | Mount every widget through `mountWidget` (Section 7), and set the reporter with `setErrorReporter` before any chunk loads (Section 17). |

---

## 17. Error Monitoring (optional)

Nothing above requires a vendor: with no reporter set, `reportError` logs to the console. To forward errors to Sentry, Application Insights, Datadog, Raygun, or anything else, create **one** module that calls `setErrorReporter`, and import it **once** as the first import of `runtime.ts` so the reporter exists before any chunk can fail. Sentry is the example here (`npm install @sentry/vue`, `^10.53` at the time of writing):

```typescript
// assets/src/vue3/lib/monitoring-sentry.ts  (only exists if you use Sentry)
import * as Sentry from '@sentry/vue'
import { setErrorReporter } from './error-reporting'

// DSN/environment are emitted server-side (e.g. a small partial that sets window.SENTRY_CONFIG).
// Errors only: no Replay / BrowserTracing imports, so they tree-shake out of the bundle.
// Missing config -> nothing is installed and reportError just logs.
const cfg = (window as { SENTRY_CONFIG?: { dsn?: string; environment?: string } }).SENTRY_CONFIG
if (cfg?.dsn) {
  Sentry.init({ dsn: cfg.dsn, environment: cfg.environment, integrations: [] })
  setErrorReporter((err, context) => {
    Sentry.withScope((scope) => {
      scope.setTag('source.framework', 'vue')
      if (context) { scope.setContext('widget', context) }
      Sentry.captureException(err)
    })
  })
}
```

```typescript
// runtime.ts - first import
import './monitoring-sentry'
```

The sink already carries the widget name, component name, and lifecycle hook (`info`) that `mountWidget` collects. Sentry's own Vue integration, `Sentry.attachErrorHandler(app, { attachProps: true, logErrors: true })`, would additionally attach component props — but it takes over the `app.config.errorHandler` slot, so if you prefer it, call it inside `mount.ts` in place of the sink handler (never in widget code), and accept that `mount.ts` then imports the vendor. Keeping the boundary vendor-free means dropping the SDK is a one-file delete. Whatever product you use, tag events per call (as above) rather than through a global initial scope, so a React bundle running alongside during a migration can tag its own.

---

## Appendix: File Checklist

When you're done, you should have these files (sources in [`reference/`](reference/) where marked ↗):

**C# (Controls project):**
- [ ] `Code/Util.cs` ↗ [`server/Util.cs`](reference/server/Util.cs)
- [ ] `Mvc/Controllers/Vue3Controller.cs` ↗ [`server/Vue3Controller.cs`](reference/server/Vue3Controller.cs)
- [ ] `Mvc/Models/Vue3/Vue3WidgetModel.cs` ↗ [`server/Vue3WidgetModel.cs`](reference/server/Vue3WidgetModel.cs)
- [ ] `Mvc/Controllers/Faq/FaqController.cs` ↗ [`faq-widget/FaqController.cs`](reference/faq-widget/FaqController.cs)
- [ ] `Mvc/Controllers/DevLogin/DevLoginController.cs` ↗ [`dev-login/DevLoginController.cs`](reference/dev-login/DevLoginController.cs)

**Razor (Web project):**
- [ ] `Mvc/Views/Shared/Vue3.cshtml` ↗ [`server/Vue3.cshtml`](reference/server/Vue3.cshtml)
- [ ] `Mvc/Views/Faq/Faq.Default.cshtml` ↗ [`faq-widget/Faq.Default.cshtml`](reference/faq-widget/Faq.Default.cshtml)
- [ ] `Mvc/Views/DevLogin/Default.cshtml` ↗ [`dev-login/Default.cshtml`](reference/dev-login/Default.cshtml)

**Frontend (ResourcePackages/MyTheme/):**
- [ ] `package.json` ↗ [`package.json`](reference/package.json)
- [ ] `tsconfig.json` ↗ [`tsconfig.json`](reference/tsconfig.json)
- [ ] `components.json` ↗ [`components.json`](reference/components.json)
- [ ] `vite.config.ts` ↗ [`vite.config.ts`](reference/vite.config.ts)
- [ ] `GridSystem/Templates/tw-grid-*.html`, `card.html`, `well.html` ↗ [`GridSystem/Templates/`](reference/GridSystem/Templates/)
- [ ] `assets/src/vue3/lib/runtime.ts` ↗ [`lib/runtime.ts`](reference/lib/runtime.ts)
- [ ] `assets/src/vue3/lib/widget-registry.ts` ↗ [`lib/widget-registry.ts`](reference/lib/widget-registry.ts)
- [ ] `assets/src/vue3/lib/mount.ts`
- [ ] `assets/src/vue3/lib/error-reporting.ts`
- [ ] `assets/src/vue3/lib/monitoring-sentry.ts` (optional — only if you wire a vendor, Section 17)
- [ ] `assets/src/vue3/lib/utils.ts`
- [ ] `assets/src/vue3/lib/styles/globals.css` ↗ [`globals.css`](reference/globals.css)
- [ ] `assets/src/vue3/env.d.ts` (Vue SFC type shim) ↗ [`env.d.ts`](reference/env.d.ts)
- [ ] `assets/src/vue3/lib/components/ui/` (shadcn-vue components)
- [ ] `assets/src/vue3/widgets/Mvc/Views/Faq/index.ts` ↗ [`faq-widget/index.ts`](reference/faq-widget/index.ts)
- [ ] `assets/src/vue3/widgets/Mvc/Views/Faq/FaqApp.vue` ↗ [`faq-widget/FaqApp.vue`](reference/faq-widget/FaqApp.vue)
- [ ] `assets/src/vue3/widgets/Mvc/Views/Faq/types.ts` ↗ [`faq-widget/types.ts`](reference/faq-widget/types.ts)

**Layout:**
- [ ] Your layout `.cshtml` includes `@Html.Partial("Vue3")` at end of body
