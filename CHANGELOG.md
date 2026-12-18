# Changelog

All notable changes to **SitefinityCommunity.Mcp** are documented here. This project follows [Semantic Versioning](https://semver.org/).

## [3.12.0] — 2026-12-18

Adds `sitefinity_list_assemblies` to inspect deployed `bin` DLLs and `Web.config` binding redirects directly from the running site. **Update both sides**: the MCP server, then the plugin with `sitefinity-comm-mcp update-plugin --target "<Sitefinity web project>"` (rebuild and recycle). This release adds three plugin files (`McpAssembliesService.cs`, `McpAssemblyInventory.cs`, `McpAssemblyReader.cs`), so use `update-plugin` or `install-plugin.ps1` rather than copying files by hand; both register them in the `.csproj`.

### Added

- **`sitefinity_list_assemblies` (backed by `GET /mcp/assemblies`).** Read-only tool that lets an assistant verify a suspected missing or mismatched DLL instead of guessing from "Could not load file or assembly" errors.
  - **Bin DLL inventory:** reads top-level DLLs in the site's `bin` folder without loading code into the AppDomain, returning `FileName`, assembly `Name`, `AssemblyVersion`, `FileVersion`, `PublicKeyToken`, `Culture` and `Status` (`Managed`, `NativeOrInvalid`, or `Unreadable`).
  - **Binding-redirect comparison:** reads `<runtime><assemblyBinding>` `<dependentAssembly>` entries from `Web.config` (`Name`, `PublicKeyToken`, `Culture`, `AppliesTo`, `OldVersion`, `NewVersion`) and compares each redirect against the full `bin` folder, reporting `BinStatus` (`Match`, `VersionMismatch`, `IdentityMismatch` when public key token or culture differs, `Present` when no `newVersion` is set, `NotInBin`, or `Unknown`).
  - **Version and GAC accuracy:** redirects compare `NewVersion` to `AssemblyVersion`, not `FileVersion`, and both versions are returned. A redirect target absent from `bin` is reported as `NotInBin` without claiming the app cannot load it, since it may still resolve from the GAC or another probing path. Unreadable folders and external or encrypted `<runtime>` configuration are reported in `Warnings`.
  - **Filtering and paging:** accepts an optional case-insensitive `name` substring filter (with an optional `.dll` suffix, for example `Newtonsoft.Json.dll`) and `skip`/`take` paging (default 50 per list, max 100) with `NextSkip`. Verified live on a Sitefinity 15.4 site (355 DLLs and 176 binding redirects inventoried, catching five redirects whose public key token did not match the deployed DLL).
- **New admin toggle: Assemblies** (Sitefinity Admin > Advanced > McpSettings > **Assemblies** > `Enabled`, default on). Switching it off makes `GET /mcp/assemblies` return HTTP 403 and causes the MCP server to refuse `sitefinity_list_assemblies` up front via the `/mcp/ping` feature roster.

## [3.11.0] — 2026-12-17

Moves to .NET 11, adds a config reader fix, and adds page-migration guidance to the skills. (3.10.1 was prepared but never published; its changes ship here.) **Update both sides**: the MCP server, then the plugin with `sitefinity-comm-mcp update-plugin --target "<Sitefinity web project>"` (rebuild and recycle). This release adds one plugin file (`McpConfigOverrides.cs`), so use `update-plugin` or `install-plugin.ps1` rather than copying files by hand; both register it in the `.csproj`.

### Changed

- **Built on .NET 11.** The server now targets `net11.0`. The npm package and the GitHub release binaries are self-contained, so nothing changes for you: no .NET install is needed. Only building from source needs the .NET 11 SDK.
- **Run it with `npx`, no install or clone.** The README now shows an `.mcp.json` entry that launches `npx -y sitefinity-comm-mcp@latest`, so the server stays current without `npm update`.
- **The npm launcher fetches the binary on first run if the install step was skipped.** npm can skip install scripts (`--ignore-scripts`, or newer npm's install-script approval), which used to leave the command failing with "binary not found".

### Fixed

- **`sitefinity_get_config_section` no longer hides overrides inside nested settings.** In the default overrides-only mode, a value changed under a nested element (for example `MobileApp.Enabled` in a custom section) was reported as a default and left out, so the tool could say a flag was off when Advanced Settings showed it "(Modified)". Overrides are now taken from Sitefinity's own record of which values were loaded from a config file or the database, at every level: top-level settings, nested elements and collection items. Untouched settings are still left out, and large sections such as `ContentViewConfig` stay small and fast.
- **Config reader redaction now honours Sitefinity's own secret marker.** Values of properties Sitefinity flags as secret (`ConfigProperty.IsSecret`) are now always withheld. The flag is internal on Sitefinity 15.4, so the check was not taking effect before; other redaction rules were unaffected.

### Improved skills

- **`sitefinity-page-surgery`: permissions and personalization survive a migration.** A new section covers how widget permissions and personalized variants behave when pages are rewritten. New controls start with Everyone `View`. Publish copies permission rows add-or-overwrite and never removes one. Personalized variants have `page_id` NULL and are deleted along with their master. The section gives migration rules (never merge widgets with different audiences, assert the viewer set when re-creating, move personalized masters only in place), a checklist step, and verification SQL for live permissions and variants.
- **`sitefinity-page-surgery`: deleting a layout orphans its children.** `OpenAccessPageProvider.Delete` removes only the layout control, so migration code has to delete the widgets in its column placeholders first, as the zone editor does.
- **`OriginalControlId` is documented as a two-hop chain (temp → master → live)** in `sitefinity-database-structure`, its relationship map, `sitefinity-page-surgery` and `sitefinity-best-practices`. A temp-draft control points at the master draft's control, never at a live one. Code that matched temp controls to live rows directly never found a match. The revert walkthroughs now say which ids a snapshot carries.

## [3.10.0] — 2026-11-30

A redaction, reliability and quality release, plus opt-in Skills over MCP. **Update both sides**: the MCP server, then the plugin with `sitefinity-comm-mcp update-plugin --target "<Sitefinity web project>"` (rebuild and recycle). No new plugin files. Older plugins keep working with the new server, which also applies its own redaction to their log output.

### Improved redaction

- **Log redaction in remote mode.** `sitefinity_read_log_file`, `sitefinity_search_logs` and the last-error endpoint are now redacted by the plugin, with the MCP server adding a second pass for older plugins.
- **Search matches after redaction.** Log search now matches against redacted text, the same rule form-response search uses. It stays fast on large log sets because only matching lines are redacted.
- **Widget properties.** `sitefinity_get_page_details`, `sitefinity_get_widget_properties` and `sitefinity_get_page_widget_tree` now blank credential-named properties (including `AppKey`-style settings) and scan every value. `sitefinity_where_used` property search and the form-field `Debug=true` dump follow the same rules.
- **Settings search** no longer reports how many hits came from administrator-excluded sections, and fills its pages normally when sections are excluded.
- **Config reader** now withholds McpConfig's own access lists (`AllowedIpRanges`, `TrustedProxies`, `ExcludedSections`, `ExcludedFields`).
- **More credential formats recognised**, on both sides: `Basic` auth headers, API-key headers (including `X-MCP-API-Key`), `SharedAccessKey` / SAS signatures, credential-style URL parameters, credential-named JSON properties, PEM private keys and quoted passwords. A new test keeps the server and plugin redactors identical.

### Improved

- **Log reading** takes only the end of large files, and line-based logs such as `McpAudit.log` are read one entry per line.
- **Clearer errors:** an invalid search pattern returns a 400 with the reason; a disabled plugin and a throttled address each get their own message, which `sitefinity_check_status` explains; tools report failures as proper MCP errors.
- **`sitefinity_list_page_routes`** shows each page's real published or draft state and leaves out pages in the recycle bin.
- **Form-response search** scans the newest submissions in batches with a size and time limit, noting in `Warnings` when it stops early.
- **Restart handling:** a Sitefinity restart mid-session is detected and recovered from automatically, and the capability check also runs after waiting for a site to start.
- **`sitefinity_list_environments` and `sitefinity_set_default_environment`** work even when the selected site is down.
- **Plugin update advice** recommends `sitefinity-comm-mcp update-plugin`, and appears for any list or search endpoint the installed plugin doesn't have yet.
- **Admin settings** are named correctly when Forms > Allow Responses or Config Reader > Excluded Sections blocks a call.
- **API route discovery** times out after 5 seconds instead of 100.
- **`install-plugin` / `update-plugin`** remove plugin files a newer version no longer ships and leave the project file tidy on repeat runs.
- **`install-skills.ps1`** replaces linked skills safely on Windows PowerShell 5.1.

### Added

- **Skills over MCP (experimental, opt-in).** Set `"serveSkills": true` in `sitefinity-mcp.json` and the server serves its 18 bundled skills itself through the MCP Skills extension (SEP-2640): `skills/list`, `skills/get`, and each file as a `skill://` resource with a SHA-256 manifest. The skills are built into the server, so they update with it. Uses the new `ModelContextProtocol.Extensions.Skills` 2.4.0 package.
  - **Why it is off by default:**
    - Claude Code, Copilot and Cursor don't read skills from MCP servers yet, so turning it on today only adds about 56 `skill://` entries to the server's resource list.
    - Anyone who also installed the skills with `npx skills` or `install-skills.ps1` would get a second copy of all 18 once their client supports it.
    - The SDK marks the Skills API experimental (`MCPEXP005`), so only people who opt in should depend on it.
  - **When to turn it on:** once your MCP client supports MCP Skills (see the [client matrix](https://modelcontextprotocol.io/extensions/client-matrix)). Set `"serveSkills": true` and remove the file-installed copies at the same time. MCP Inspector already supports it if you want to try it now.
- **New skill `sitefinity-incident-triage`:** an operator playbook for an erroring, slow or crashed site, covering which MCP diagnostics to run in which order and how to read them.

### Changed

- **`sitefinity-page-controls-map` is merged into `sitefinity-page-inspector`** (still 18 skills). Its folder holds a short "retired" placeholder so `npx skills update` replaces the old copy; delete that folder when you see it. `install-skills.ps1` removes retired skills automatically.
- **Skill refresh:** `sitefinity-best-practices` gains a question-to-tool map and a fuller AdminApp entry; `sitefinity-page-inspector` starts with the widget tree and `where_used`; `sitefinity-debloat-repo` and `sitefinity-binding-doctor` have clearer, non-overlapping descriptions; `sitefinity-vue3-vite8-guide` is vendor-neutral, with its large templates moved to `reference/`.
- **Server instructions** now point to every tool by the question it answers.
- **The designer-attributes MCP resource** is served straight from its skill, so there is one copy.
- **Packages:** `ModelContextProtocol` 2.4.0. Test packages updated and pinned.
- **CI:** build and unit tests on every push and pull request, with version and `AGENTS.md` consistency checks; releases run the unit tests before publishing.
- **Docs:** README, npm README, plugin README, `CLAUDE.md` and `AGENTS.md` refreshed. The plugin README now lists every endpoint and notes that `Enabled` starts off.

## [3.9.0] — 2026-10-06

Plugin security release. **Update both sides**: the MCP server (`npm install -g sitefinity-comm-mcp@latest`, then restart your MCP client) and the plugin. This release adds one new plugin file (`McpIpAccess.cs`), so install the plugin with `install-plugin.ps1` (then rebuild and recycle) rather than copying files by hand. The script registers the new file in the `.csproj`. Nothing changes for an existing install until an administrator fills in the new settings.

### Added

- **Optional IP restriction** (Sitefinity Admin > Advanced > McpSettings > **IP Restrictions**). This is an extra layer on top of the API key, and it is off by default.
  - **Allowed IP Ranges** takes comma-separated addresses and CIDR ranges, IPv4 and IPv6 (`203.0.113.7, 10.0.0.0/8, 2001:db8::/32`). When it is set, any other address gets HTTP 403 before its API key is even compared, and it never touches the brute-force throttle. Leave it blank for no restriction.
  - **Trusted Proxies** is for sites behind a reverse proxy, load balancer or CDN. `X-Forwarded-For` is read **only** when the direct connection comes from a listed proxy. The header is then walked right to left, skipping trusted hops, and the first untrusted address is the client. This is the same model as ASP.NET Core's forwarded-headers middleware. With Trusted Proxies blank, the header is ignored completely, because any caller can forge it. When trusted proxies are configured, the throttle also buckets by the resolved client.
  - **It fails closed**, unlike the throttle. A non-blank value with nothing valid in it refuses every request. So do an unparsable client address, a forwarded chain that can't be resolved (a garbled hop, more than 20 hops, or only proxies listed), and any error while evaluating the settings. IPv4 must be four plain decimal octets: `10`, hex and octal spellings are rejected, because `IPAddress.TryParse` would silently read them as different addresses.
  - **The denial is explained.** The 403 names the address the site saw, never the configured list. The audit log records it as `auth=ip-denied`, and appends `client={address}` to any line where a trusted proxy forwarded the request.
- **The MCP server now recognizes an IP denial.** Before this release, any 403 from `/mcp/ping` was reported as "API key mismatch". An IP denial now produces its own message, which names the address the site saw and says where the setting lives. `sitefinity_check_status` reports it in place of a misleading plugin-version verdict. A denial is cached for 15 seconds rather than 5 minutes, so a corrected allowlist takes effect quickly.

### Fixed

- **Security elevation leaked past the read that needed it.** Several plugin handlers set `Provider.SuppressSecurityChecks = true` by hand and never reset it: dynamic type fields, module structure, the permissions reader (pages and content items), and the search-index scan. Because `GetManager()` returns a manager cached for the request, the elevation stayed on for everything after it. The handlers that did reset it switched it off unconditionally in `finally`, which breaks an outer caller that still needs it. Every site now uses Sitefinity's `ElevatedModeRegion`, which restores the *previous* state when it is disposed. A small `McpElevationScope` covers the handlers that read lazily loaded objects after a helper returns them.

## [3.8.2] — 2026-09-30

Plugin fix release. **Update the plugin** (`install-plugin.ps1`, rebuild, recycle) — the fixes are in the plugin sources, and this release adds one new plugin file (`McpPermissionVisibility.cs`), so use `install-plugin.ps1` rather than copying files by hand so it gets registered in the `.csproj`.

### Fixed

`sitefinity_get_permissions` could report a page as public when anonymous visitors were actually blocked. Three related bugs:

- **The Anonymous role was labelled "Everyone".** The built-in Anonymous role's id was mapped to the name `Everyone`, so a page with an Everyone grant and an Anonymous deny showed two "Everyone" principals, one granting View and one denying it. Everyone, Anonymous, Authenticated and Owner are distinct application roles with distinct ids, and each is now classified by its own id (Everyone is resolved from the AppRoles configuration, since `SecurityManager.EveryoneRole` is internal).
- **`isPublic` ignored denies held by other roles.** It was set when any row whose *display name* was "Everyone" had an effective View, so an Anonymous deny never counted. Visibility is now computed per audience by principal id, deny-wins across every role the audience belongs to:
  - `isPublic` (an anonymous visitor): Everyone or Anonymous grants View, and neither denies it.
  - `isAuthenticatedAccessible` (any signed-in user): Everyone or Authenticated grants View, and neither denies it. The old "public implies authenticated-accessible" shortcut is gone: an Anonymous-only grant does not reach signed-in users, and an Authenticated deny is no longer cancelled by the page being public.
  - The summary line now states the same thing as the two flags, including "Not public; any signed-in user can view it" and "Viewable by anonymous visitors only".
- **Users were reported as `principalType: "Role"`.** On Sitefinity 15.4, `SecurityManager.IsPrincipalRole` returns true for *any* id (`RoleManager.RoleExistsInAnyProvider(Guid)` discards the result of its final app-role check and returns true). Principals are now checked as users first (`IsPrincipalUser`), then as roles through `SecurityManager.GetRoleOrAppRole`, and fall back to `Unknown` — a user is never typed as a Role.

### Added

- Unit tests for the visibility rules. They live in the new dependency-free plugin file `McpPermissionVisibility.cs`, which the test project compiles in directly, so the rules are tested without a Sitefinity runtime.

## [3.8.1] — 2026-09-23

Skills-only release. No MCP server or plugin behavior changes. Only the version number moved, so a plugin already on 3.8.0 does not need reinstalling.

### Fixed

- **`sitefinity-database-structure`: the page-draft `Synced` flag was documented on the wrong table and read the wrong way.**
  - The flag is bit 1 of the **master draft's** `sf_draft_pages.flags` (`PageDraft.Masks.Synced`). It is not in `sf_page_data.flags`, which is a different field.
  - **When it is set:** on every CheckIn (so every publish), and when the zone editor's "discard draft" action finds the temp and master versions equal (`ZoneEditorService.DiscardPageDraft`). Both paths go through `PageManager.SetMasterSynced`.
  - **When it is cleared:** on every `LifecycleDecoratorPages.GetMaster` call, which means every `EditPage` and every time the editor opens, and when `Edit` creates a new master.
  - **What a clear bit means:** someone checked the page out and never checked it in. It does **not** mean the page has unpublished changes. Queries that used it to find pending work were overcounting pages that someone had only opened.
  - **What to use instead:** a page has pending work when its master draft's `LanguageVersion` is higher than the live row's (`LifecycleExtensions.HasDraftNewerThanPublished`, the same check the Pages grid uses for "newer than published"). The edit lock is `sf_page_data.locked_by`. A temp draft on its own is not a lock.
- **`sitefinity-page-surgery`: migration guidance now matches how checkout and discard actually work.**
  - **`EditPage` always refreshes the temp draft.** When the page is unlocked, `EditPage` copies the master over the existing temp draft. The migration therefore starts from the master, never from whatever an earlier temp draft held.
  - **Pending work and locks, as the backend Pages grid decides them.** "Newer than published" compares the master draft's `LanguageVersion` with live, and "locked" means `PageData.LockedBy` is set. A migration should use these two checks before overwriting a page, not draft timestamps and not the `Synced` bit.
  - **`DeletePageTempDrafts` has limits.** It deletes only temp drafts whose version differs from live, because `DeleteTempAfterPublish` is false. It clears `LockedBy` when the caller holds the lock or has permission to unlock. It never touches the master draft, and it needs `SaveChanges` afterward. The "concurrent editor sessions" pitfall now includes this caveat.

### Updating

Run `npx skills update` (add `-g` if you installed the skills globally), or re-run `install-skills.ps1`. No new skills were added in this release, so `update` is enough.

## [3.8.0] — 2026-09-08

### Added

- **New skill `sitefinity-dynamic-content-sql` (18 skills).** Gets Module Builder content out of the database as flat rows for reports, Power BI, audits and migration inventories, where the classic pain is that one item is spread over `sf_dynamic_content`, a per-type table, mangled junction tables and `sf_content_link`. The skill covers:
  - **The storage model** — lifecycle columns vs field values, one row per state (Master / Temp / Live / Deleted) each with its own per-type and junction rows, what unpublish, expiry and delete actually do to those rows, hierarchy (`parent_id` always points at the parent's master), taxonomy vs multi-select Choices junctions (`val` is a taxon id or a choice value), single-select Choices, related data and media through `sf_content_link` with its per-lifecycle availability flags, Address fields (`sf_addresses`), Link fields (JSON), default URLs, owners.
  - **Resolving a type to its tables** from the platform's own metadata — `sf_meta_data_mapping` first, naming convention second, and a column-signature match for types whose table carries a hand-chosen name; junction tables through `sys.foreign_keys` (they are not in the mapping) with a name-mangling-aware match back to the field.
  - **Publication state** — Published / Scheduled / Expired / Unpublished / Draft / Deleted derived from the rows and the scheduler, reconciled against the approval trail and raw counts.
  - **`reference/flatten-dynamic-content.sql`** — a generator with four modes: `select` runs the flattened query, `sql` returns it, `view` creates one view per type for BI, and `poco` emits the matching C# row class. Every taxonomy, multi-choice, related-item and address field becomes a JSON column with PascalCase keys. Runs as a plain batch with no DDL rights, or wrapped as a stored procedure; inputs that reach generated code are validated.
  - **`reference/FlatRowSupport.cs`** — base row class, `TaxonRef` / `RelatedRef` / `AddressRef`, and null-safe parsers using `ServiceStack.Text` (already in every Sitefinity bin folder, no `JsConfig` changes), with Dapper and EF Core mapping notes. Compiles on .NET Framework 4.8 and .NET 8.
  - Verified on Sitefinity 15.4 against a production-sized database across eight type shapes, including two types whose tables carry hand-chosen names; the generated class was compiled and exercised against the bundled ServiceStack.Text.

### Changed

- **`sitefinity-database-structure`** corrects the junction-table guidance: Module Builder junction tables are not listed in `sf_meta_data_mapping` (find them through `sys.foreign_keys`), the mapping can miss whole types, multi-select Choices fields also produce junction tables (`val` is the choice value, not a taxon id), and `sf_url_data.item_type` can be NULL on dynamic rows.
- **`sitefinity-best-practices`** routes flat-SQL / reporting questions to the new skill and states the table-discovery rule.
- **`sitefinity-react-vite8-guide` is vendor-neutral.** `mountWidget` now lives in `mount.tsx` with a hand-rolled error boundary that forwards to a pluggable `reportError` / `setErrorReporter` sink; `@sentry/react` is no longer a required dependency or a file name, and Sentry appears only in an optional "8a" wiring example (any monitoring SDK fits the same seam). bun and oxlint/oxfmt are described as the reference project's choices rather than requirements, with npm / ESLint / Prettier called out as equivalent. The Vue guide's description, the README row and the skill router were reworded to match.
- **README** install guidance recommends the global (`-g`) install and notes that `npx skills update` never adds new skills, so a release that ships a new skill needs `add` again.

## [3.7.0] — 2026-09-08

### Added

- **`sitefinity-api-helpers` skill** — a verified cheat sheet of the platform helpers production Sitefinity code actually reaches for, so custom code stops re-implementing them badly: `ToSitefinityUITime` and the other `DateTime`/string extensions, `GetValue` / `GetString` / `SetValue` on any data item, `GetRelatedItems` and content links, lifecycle helpers (`GetLive`, `IsPublished`), media URL resolution, page URLs, identity and permission checks (`ClaimsManager`, `RoleManager`, `IsGranted`), elevated privilege, design/preview/index mode detection, `TypeResolutionService`, and `Config.Get`. Every signature was verified on Sitefinity 15.4.8636 and cross-checked against real-world usage, with call counts noted where they show which helper is the idiom.
- **`sitefinity-react-vite8-guide` skill** — the React 19 counterpart to the existing Vue 3 guide: React 19 + Vite 8 (Rolldown) + Tailwind CSS v4 + shadcn/ui on classic Sitefinity MVC (`MvcControllerProxy` widgets, **not** the ASP.NET Core Renderer). Covers data-island widgets, per-widget code splitting, the React root lifecycle inside Sitefinity's page editor (mount, remount, teardown), keeping content search-indexable, error boundaries with a pluggable error-reporting hook, the HMR dev server, and lint/format tooling — plus how to migrate widgets over from the Vue 3 guide.

### Changed

- **`sitefinity_where_used` widget `Origin`** now reports `"custom"` for any widget whose controller/type namespace is not Sitefinity's own (`Telerik.Sitefinity.*`, `Progress.Sitefinity.*`), `"sitefinity"` for the platform's, and `"unknown"` only when no type is present. The previous build hard-coded one site's namespace and labelled everything else `"unknown"`.
- **Skills**: `sitefinity-database-structure` rewritten with corrected table mappings and relationship logic, verified on Sitefinity 15.4.8636 against a live database, with a column-by-column relationship map and re-runnable verification queries under `reference/`; companion page skills corrected (the schema has FKs, but only on structural tables; form controls use `content_id` / `id3`; what a version snapshot restores). Example emails and site names in docs and tests replaced with neutral placeholders.
- **`sitefinity-adminapp-extensions`** rewritten and verified against Sitefinity 15.4: how bundles are discovered, concatenated (file-name order), cached and served (`/admin-bridge/extensions`, `sf:DisableAdminAppExtensionsCache`); the full v1 extension-point surface (fields, widget designers, commands, columns, item hooks, field bindings, editor, selectors, notifications, themes, tree, DAM); `FieldBase` as it really is; the `shortText` vs `shortTextDefault` rule and the 34 `FieldTypes` members the 15.3 typings lack; the `widget-undefined` key for complex sub-fields; `HTTP_PREFIX` as the `sfprefix` sentinel; and where the official samples repo is stale.
- **`sitefinity-widget-expert`** gains a verified routing section: how extra URL segments start as an implicit 404, which mechanisms mark them resolved (`[RelativeRoute]`, `IRouteMapper`, convention dispatch, `RouteHelper.SetUrlParametersResolved`), why `HttpNotFound()` matters, and how `ViewBag.Title` / `MetadataFields` + `PageTitleMode` become the page title.
- **Skill consolidation (18 -> 17).** `sitefinity-toolbox-icons` is folded into `sitefinity-widget-expert` as its "Toolbox icons" section (icon classes, verification, page-editor MVC badge CSS). `sitefinity-widget-expert` no longer duplicates the attribute catalogue - its fifteen attribute sections are replaced by a one-screen working set that points at `sitefinity-designer-attributes`, which now links back. Removes ~200 lines that had already drifted between the two files. Every toolbox icon class now carries a description of what its tile actually shows (all 57 tiles inspected), grouped by what a widget *does* rather than by Sitefinity's original module, with the labelled sheet shipped as `reference/toolbox-icons-sheet.png`.

## [3.6.0] — 2026-08-28

### Added

- **`sitefinity_get_scheduled_task_status`** — the "is something running, hung, or broken right now?" tool, backed by the new `GET /mcp/scheduled-tasks` endpoint reading Sitefinity's `SchedulingManager`. Two sections, both bounded status-filtered queries — the scheduled-task store is **never** enumerated:
  - **RunningNow** (cap 25) — every genuinely running task, with `Name` (its CLR type, as the admin's Scheduled tasks screen shows it), the item it is working on, `StartedUtc` / `StartedLocal`, `StartedSource` (Sitefinity has no dedicated "started" column, so the proxy used is stated rather than implied), `RunningForSeconds`, reported progress, and `IsSearchIndexRebuild` + `IndexName` for reindex tasks. A large `RunningForSeconds` on a normally-quick task is a hung task.
  - **Failed** (cap 10, newest execution first) — task rows whose scheduler status is `Failed`, with `ScheduledForUtc` / `ExecutedOnUtc` (and both local forms) and the failure message. This is the section nobody looks at: a reindex that failed weeks ago sits here silently while search serves stale results.
  - **A row counts as running only when `IsRunning` AND its scheduler status is `Started`.** Sitefinity leaves `IsRunning` set on rows that later failed or were left pending, so filtering on it alone reports months-old failed and pending tasks as running — and double-lists the failed ones, which also appear in **Failed**. When the status cannot be read at all, `RunningNow` comes back empty rather than unfiltered: a wrong "running" claim sends someone hunting a process that ended months ago.
  - Successfully completed rows are deliberately **not** returned — the scheduler deletes them, so the table is not a history. `HistoryNote` points at `sitefinity_search_logs` with the pattern `Scheduler: Task executed`.
- **`sitefinity_list_search_indexes`** — the "why is search stale?" tool, backed by `GET /mcp/search-indexes`. Lists **every** configured search index (a search-index pipe on a publishing point; uncapped, since sites have a handful) with catalog name, admin title, publishing point, backend/provider, active state, whether the backend says the index `Exists`, `DocumentCount` where a count is obtainable, `LastUpdatedUtc` / `Local` plus `LastUpdatedSource` (the on-disk catalogue folder for file-backed backends, otherwise the publishing point's last publication date), `IsRebuilding` + `RebuildProgress`, `ContentSources`, and — usually the whole answer — **`LastReindexStatus`** (`running` / `failed` / `completed` / `unknown`) with `LastReindexUtc` / `Local`, cross-referenced against the scheduler's own reindex rows.
  - **Reindex cross-referencing matches on a normalized name.** A scheduled-task row names an index the way the admin does (`Docs Index`); the pipe names it the way a search query does (`docs-index`). Comparing those literally matches nothing, which would leave a failed reindex showing `LastReindexStatus: "unknown"` on exactly the indexes that are broken. The display name is compared first, then both sides fall back to a form with case and separators stripped.
  - Each index carries **both names** — catalog `Name` and display `Title` (never blank: it falls back through the publishing point's localized title and name to the catalog name) — so agents and humans recognize the same index.
  - `Title` is **never a type name.** The pipe's `UIName` is the pipe TYPE's label (`SearchIndexPipe`) on at least some Sitefinity versions — worse than blank, because it looks like a real answer — so candidates that name a pipe or type are rejected outright, the publishing point's title and name are preferred, and the title is otherwise **derived** from the catalog name (`docs-index` to `Docs Index`). `TitleSource` says which was used.
  - `Backend` falls back to the concrete search service type when the pipe names no provider. Sitefinity's search-service **decorators are unwrapped** by scanning the wrapper's own properties and fields for the first member whose value is itself a search service — identified by TYPE, since the member is not named consistently across versions.
  - **When the backend stays hidden the response degrades honestly:** `Backend` and `DocumentCount` report `null` rather than the wrapper's type name, the index-folder probe is skipped, and a single response-level warning names the wrapper and says what is unavailable — instead of a near-identical note on every index. Last-updated still falls back to the publishing point's last publication date.
  - **Every publishing provider is queried, search provider first.** Sitefinity keeps search indexes under their own publishing provider — `PublishingConfig.SearchProviderName` (`SearchPublishingProvider`) — while `PublishingManager.GetManager()` opens the default `OAPublishingProvider`, so a default-provider scan finds nothing on a site that plainly has indexes. The pipes are read from `GetPipeSettings()` directly rather than by walking publishing points (an index whose point cannot be traversed is still found), with provider-level security suppressed since an MCP request carries no Sitefinity identity. `ProvidersScanned` reports which providers were queried and each index carries its `PublishingProvider`, so an empty list is diagnosable rather than merely wrong.
  - Everything is resolved defensively and reflectively: the search API differs across Lucene, Azure Search, Elasticsearch and hybrid backends, so anything unobtainable produces a **per-index** `Warnings` entry and a null field rather than a guess or a 500. A null `DocumentCount` means "not obtainable here", never "empty".
- **Plugin version handshake.** `GET /mcp/ping` now reports `PluginVersion` from the new `McpPluginInfo.Version` constant, and `ApiKeyValidationService` caches it alongside the capability roster on the same ping (no extra round trip). `sitefinity_check_status` prints the MCP server version, the site plugin version, and a verdict — and a 404 from any plugin route is mapped to the same advice, naming both versions.
  - **Never just "out of date".** Every mismatch message carries the fix: a plugin behind the server gets the four steps (pull the repo at the matching tag, run `install-plugin.ps1 -Target "<Sitefinity web project>"`, rebuild the solution, recycle the app pool); a server behind the plugin gets `npm install -g sitefinity-comm-mcp@latest` plus a client restart; a plugin from 3.5.0 or earlier reports no version and is named as such.
  - `PluginVersionAdvisor.Compare` ignores pre-release suffixes and treats unparsable input as equal, so a malformed version can never produce a false "out of date" claim.
  - **The version now lives in FOUR places** and they must agree: the csproj `<Version>`, `npm/package.json`, `McpPluginInfo.Version`, and the `CHANGELOG.md` heading. The release skill's table was updated accordingly.
- **New capability element: Scheduled Tasks** (Admin > Advanced > McpSettings > **Scheduled Tasks**, capability constant `Tasks`, `McpTasksToolElement`). Gates both new endpoints, defaults to **enabled** like every other capability, appears in the `/mcp/ping` roster, and pre-blocks both tools client-side with the usual "disabled by the Sitefinity administrator" message. A plugin that reports no `Tasks` flag is treated as enabled, so nothing changes on upgrade.

### Changed

- `sitefinity_investigate_incident`'s description now points at `sitefinity_get_scheduled_task_status` for what is running or failing right now — the incident tool reconstructs a past moment, the scheduler tool reads the present one.
- The plugin-out-of-date 404 message is now produced centrally by `PluginVersionAdvisor` and names both versions plus the update commands, instead of the previous one-line "re-run install-plugin.ps1".

### Notes

- **Timestamps stay pre-formatted strings on the wire**, as with the incident endpoint: ServiceStack serializes a `DateTime` DTO property as `/Date(ms)/`, an instant, which destroys a server-local wall time. UTC values are `yyyy-MM-ddTHH:mm:ssZ`, local values `yyyy-MM-ddTHH:mm:ss` with no suffix, and each response states `ServerTimeZoneId` / `ServerUtcOffsetMinutes` once. `JsConfig` is never touched — Sitefinity's own backend shares the ServiceStack instance.
- All outbound strings from the new endpoints pass through `McpSecretRedactor`. A blank value is emitted as `null` rather than an empty string, so "this row has no value here" stays distinguishable from "the value was blanked out".

## [3.5.0] — 2026-08-28

### Added

- **Per-capability enable/disable in the Sitefinity admin.** Admin > Advanced > McpSettings now carries a nested element per capability — **Logs**, **Metadata**, **Content**, **Forms**, **Config Reader**, **Where Used**, **Permissions**, **Incident** — each with an `Enabled` checkbox. **Everything defaults to enabled, so upgrading changes nothing** until an administrator turns something off. Maintenance needs no new element: the existing **Allow Write Operations** flag already gates it.
  - **The plugin is the security boundary.** Every service handler calls `McpCapabilities.EnsureEnabled(...)` as its first line and returns HTTP 403 with a structured `{ Disabled, Reason }` body when the capability is off. A missing or unreadable config section **fails open** to the shipped defaults — a config read error must never silently disable a working install.
  - **Incident** additionally gates the three OS-level sources it reads: **Allow IIS Logs**, **Allow Event Logs**, **Allow HTTPERR**. A disabled source is skipped and reported as a `Warnings` entry ("IIS source disabled by administrator…") rather than failing the call — the same shape as the existing ACL-denied warnings. Candidate discovery and cross-source search honour the flags too.
  - **`GET /mcp/ping` now returns a `Features` roster** listing every capability's state (plus `Maintenance`, mirroring Allow Write Operations). The MCP server caches it alongside the existing key-validation result and refuses a disabled tool up front — "This tool is disabled by the Sitefinity administrator (Admin > Advanced > McpSettings > Forms)" — with no network call. This is a courtesy layer: the plugin re-checks on every request, so a stale roster can never grant access. A plugin that reports no roster (any build before 3.5.0) is treated as everything-enabled, so the MCP server stays fully backwards compatible.
  - A 403 carrying the capability-disabled body is mapped to the same friendly message wherever it arrives, covering a stale cached roster, a setting changed mid-session, and remote-mode log tools (never pre-blocked, because in local mode they read the filesystem directly).
- **Form submission privacy controls** under McpSettings > Forms:
  - **Allow Responses** (default on) — uncheck to keep form *definitions* readable while `/mcp/forms/{id}/responses` returns 403, so an assistant can reason about a form's shape without ever seeing what people submitted.
  - **Excluded Fields** (default blank) — comma-separated field names (`SSN, HealthCard`) stripped from every submission. Case-insensitive exact match on the field name. Removed **before** redaction and **before** `SearchTerm` matching, so an excluded field cannot be discovered by searching for its value; it is omitted entirely rather than replaced with a placeholder, and the response reports which fields were excluded.
- **Brute-force throttling and constant-time key comparison** in `McpApiKeyAttribute` (no configuration, nothing to turn on):
  - **10 failed authentication attempts from one IP within a 5-minute rolling window freeze that IP for 15 minutes**, answered with HTTP 429 and a `Retry-After` header. Requests presenting no key count as failures — they are probes.
  - **A valid key always wins.** The presented key is evaluated *before* the freeze is enforced, so a correct key unfreezes the IP and resets its counter. This prevents a lockout-DoS: bad-key traffic from the same NAT/egress address as the legitimate MCP server can never lock it out.
  - The bucket is the **direct connection IP**; `X-Forwarded-For` / `X-Real-IP` are deliberately ignored (ServiceStack's `IRequest.RemoteIp` honours them, which would let one client evade the throttle by rotating a header).
  - **Fails open by construction** — every throttle call site swallows its own exceptions, so a bug degrades to "no throttling" and a plain 401 rather than a 500. Memory is bounded at 10,000 tracked IPs, pruning expired entries first and never evicting a frozen one.
  - **Constant-time API key comparison** — walks the full length of both byte arrays accumulating inequality (seeded with the length difference) instead of returning at the first mismatch, so response timing cannot leak a key prefix. Hand-rolled because .NET Framework 4.8 has no `CryptographicOperations.FixedTimeEquals`.
  - The `Enabled` and blank-config-key checks keep their existing precedence and are unaffected.
- **Request audit log** — new **Audit Requests** setting (McpSettings, **default on**). Every request through the `[McpApiKey]` choke point, accepted or rejected, appends one line to `App_Data\Sitefinity\Logs\McpAudit.log`: `{utcIso}Z | ip={directIp} | xff={X-Forwarded-For or -} | {METHOD} {path} | {redactedQuery} | auth={valid|invalid-key|missing-key|throttled|disabled}`.
  - **Requests only, never results.** Two IP fields, deliberately never conflated: `ip=` is the direct TCP address (trustworthy, and what the throttle keys on); `xff=` is the `X-Forwarded-For` header verbatim (`-` when absent, capped at 200 chars, redactor-scanned) — the real client behind a proxy, but forgeable, so informational only.
  - **Query strings are secret-redacted** with the same per-parameter deny-list plus pattern scan used for IIS queries; newlines and pipes are stripped from every field so a crafted URL cannot forge log lines.
  - **Rejected keys are fingerprinted, never written.** An `invalid-key` line carries `attempted: len={n} prefix={6 chars} sha256={12 hex}` — enough to identify a stale or cross-environment key by hashing your own, without the log ever holding a credential (the invalid keys that occur in practice are nearly-valid ones). **A valid key is never fingerprinted in any form.**
  - Rolls at 10 MB keeping 3 archives; writes are lock-guarded and append-only. The entire path fails open — a locked file, full disk or unresolvable path degrades to no auditing and never affects the request.
  - The file lives in the standard Sitefinity Logs folder on purpose, so **the audit trail is itself MCP-inspectable** via `sitefinity_read_log_file("McpAudit.log")` and `sitefinity_search_logs`.
- **Configuration section hiding** under McpSettings > Config Reader:
  - **Excluded Sections** (default blank) — comma-separated section names hidden from the MCP entirely: omitted from `/mcp/config`, refused with 403 from `/mcp/config/{SectionName}` (re-checked against the resolved type name so an alias can't slip past), and filtered out of `/mcp/settings/search` **before** `Take` and the returned count, so a hidden section can't be inferred from a short page. A `Config` / `.config` suffix is optional — `Authentication` matches `AuthenticationConfig` and `Authentication.config` — and `*` wildcards are supported (`Auth*`, `*Security*`), matched against both the raw and suffix-stripped name with a 1s regex timeout; a malformed pattern is ignored rather than failing the call.

### Changed

- **The `IisLogPath` setting moved from the top level of McpSettings into the Incident element** (Admin > Advanced > McpSettings > Incident > IIS Log Path). 3.0.0 was never published to npm, so no install in the wild carries the old top-level property; there is no back-compat shim. Re-enter the path if you had set it on a 3.0.0 preview build.
- `sitefinity_investigate_incident`'s description now notes that individual sources can be switched off by the administrator and come back as warnings.
- Every capability gets its own named element class (`McpLogsToolElement`, `McpMetadataToolElement`, … `McpIncidentToolElement`) on a shared `McpToolElement` base, even when it adds nothing beyond `Enabled` — so a future per-tool setting has an obvious home without a config migration. All of them live in `McpConfig.cs`; the feature added no new plugin source files.

## [3.0.0] — 2026-08-28

### Added

- **`sitefinity_investigate_incident`** — one tool, three modes, for outage forensics across four log sources: Sitefinity's own logs, the site's IIS W3C access log, the Windows Application + System event logs (WAS app-pool crashes, Application Error 1000, .NET Runtime 1026), and the http.sys HTTPERR log (the 503s that never reach the site log because the app pool was already dead).
  - **Discovery** (no arguments): scans a lookback period (default 72h, max 14 days) for crash-shaped signals and returns clustered candidate incident moments, newest first.
  - **Window** (`time`): reconstructs one moment across all four sources — IIS is returned as aggregates only (per-minute counts, status histogram with sub-status, capped 5xx and slowest lists), never raw lines.
  - **Search** (`query`): sweeps every source for a case-insensitive substring (a username, an order id, a URL) — matched **after** secret redaction, so it cannot probe for redacted values.
  - Every entry carries both `TimestampUtc` and `TimestampLocal` as pre-formatted ISO strings, with the server time zone and the DST-correct offset at the queried instant — Sitefinity logs (local), W3C/HTTPERR (UTC), and event records (UTC) can no longer be misread against each other.
  - Bounded by fixed per-source caps, a 2M-line scan ceiling, a 30-second wall-clock budget, and a one-scan-at-a-time gate (HTTP 429) — partial results carry warnings, never hangs. Denied event-log or IIS-folder ACLs degrade to warnings carrying the exact `net localgroup` / `icacls` fix.
  - New plugin endpoint `GET /mcp/incident-window` (`McpSystemLogService.cs` — one new plugin source file) and new optional Sitefinity setting **IIS Log Path** (Admin > Advanced > McpSettings) overriding the auto-detected `W3SVC{siteId}` folder.
  - `cs(Cookie)` / `cs(Authorization)` columns are never read; `cs-username` and client IPs are deliberately retained (they are what makes correlation possible). All other output is secret-redacted, with IIS query strings deny-listed per parameter name.

### Changed

- **BREAKING: log tools consolidated from six to four.** `sitefinity_read_error_log`, `sitefinity_read_trace_log`, and `sitefinity_get_last_error` were removed — they differed from `sitefinity_read_log_file` only by a preset argument. `sitefinity_read_log_file` now defaults `fileName` to `Error.log` (no-args = latest errors; `count: 1` = the most recent entry with full stack trace). `sitefinity_search_logs` and `sitefinity_list_log_files` are unchanged. No plugin endpoints were removed.
- `Microsoft.Extensions.Hosting` / `Microsoft.Extensions.Http` bumped 9.0.4 → 10.0.11.
- `AGENTS.md` fully re-synced from `CLAUDE.md` (it had drifted).

## [2.0.4] — 2026-08-22

### Fixed

- **Plugin sources emitted XML doc comment warnings (CS1570/CS1574) in host Sitefinity solutions.** The plugin `.cs` files compile inside the customer's project, which usually has `GenerateDocumentationFile` enabled, so malformed doc XML surfaced as warnings in their build. Escaped a raw `&` in a query-string example, qualified a `cref` pointing at a member of another type, and replaced two `cref`s to the `PageNode.GetFullUrl()` extension method (which never resolves through the extended type) with plain `<c>` markup.

## [2.0.3] — 2026-08-18

### Fixed

- npm package README: replaced a headerless markdown table that npmjs.com's renderer appears to reject, leaving the package page blank.

## [2.0.2] — 2026-08-18

### Fixed

- **npm install failed when Git for Windows' GNU tar shadowed the system tar.** The installer extracted with absolute Windows paths, which GNU tar parses as a remote rsh host (`C:` → host `C`). Extraction now runs with relative paths from the package directory, which every tar accepts.

### Added

- npm README: `claude mcp add` one-liner for registering the server with Claude Code.

## [2.0.1] — 2026-08-18

### Fixed

- **ARM support in the npm distribution.** `npm install -g sitefinity-comm-mcp` failed outright on Windows-on-ARM and ARM Linux — the release pipeline only built x64 (plus macOS arm64) binaries and the installer's platform map rejected everything else. Releases now ship `win-arm64` and `linux-arm64` self-contained binaries as well, and the installer maps all six platforms.

## [2.0.0] — 2026-08-18

Goes all-in on the modern MCP spec — structured tool output with published schemas, human-readable tool titles, a new full-text search across all Advanced Settings — and makes installation a one-liner. Major version because the tool output contract changed: data tools now return `structuredContent` and report failures as protocol errors.

### Added

- **`sitefinity_search_settings`** — full-text search across ALL Advanced Settings via the backend `advanced-settings-search` Lucene index (Sitefinity 14.1+). Answers "which section is setting X in?" — the question a section dump can't, because it requires already knowing the section. Each hit carries the setting's caption, breadcrumb path, and owning section, ready to feed into `sitefinity_get_config_section` + `pathFilter`. Implemented fully reflectively on the plugin side (the search API drifts across Sitefinity versions); when the index is disabled or missing, the response sets `IndexAvailable: false` and explains how to enable it instead of erroring. Result values are secret-redacted — the index stores config values.
- **Structured tool output (`UseStructuredContent`).** The 16 data-returning tools (config, content, forms, pages, permissions, taxonomies, templates, where-used, maintenance) now return typed response models: each publishes an `outputSchema` in `tools/list` and returns `structuredContent` alongside the text, so clients can consume results without parsing JSON out of a text block. The 6 human-formatted tools (logs, status, routes, environments, site info) intentionally stay textual.
- **Human-readable `Title` on all 32 tools** (e.g. "Search Advanced Settings") for clients that render tool lists.
- **One-line installation.** The server is now a packaged dotnet tool: `dotnet tool install -g SitefinityCommunity.Mcp` puts `sitefinity-mcp` on PATH — no clone, no build. Releases also attach self-contained single-file binaries (win-x64, linux-x64, osx-x64/arm64) that run without any .NET install.

### Changed

- **Tool errors are now protocol errors.** Data tools throw `McpException` instead of returning `"Error: ..."` strings — clients see a proper `isError` result with the same guidance text (plugin-missing hints, write-gate refusals, validation messages).
- **`ToolOutputLimiter` also bounds `structuredContent`.** An oversized structured payload is serialized into the same JSON-RPC frame as text and can kill the transport just as easily; since a sliced JSON object is useless, an over-limit structured payload is dropped whole with an explanatory note while the (truncated) text carries the data.

### Fixed

- **`sitefinity_list_page_routes` regained its diagnostic detail.** Each page line again carries `[Published]`/`[Draft]` status and a `[URL eval: Mode]` flag when URL evaluation routes sub-paths into the page; both route tools print "No issues detected." when the warnings list is empty.
- `McpSettingsSearchService` registered in `McpServicePlugin` (service registration is an explicit list, not assembly scan).
- Settings search queries are built the way Sitefinity's own query builder does it — an OR `SearchQueryGroup` of per-field `SearchTerm`s (the Lucene service compiles `SearchGroup`, not `Text`), executed under `RunWithElevatedPrivilege` because the secured `advanced-settings-search` publishing point silently returns an empty set for non-backend identities. Result paths are rendered as readable breadcrumbs (`contentViewConfig > ContentViewControls > … > Fields > HighContrast`).

### Upgrading

The plugin changed (new service + registration), so redeploy the plugin source (`install-plugin.ps1` — a NEW file must be registered in the `.csproj`, so use the installer, not a bare copy) and recycle. Restart the MCP server for the client-side changes. **Behavior change for API consumers:** data tools now return results in `structuredContent` (camelCase keys per SDK convention) and report failures as `isError` results instead of `"Error: ..."` text.

## [1.8.0] — 2026-08-18

Fixes a config dump large enough to kill the MCP connection outright, and adds a transport-level backstop so no tool can do that again.

`sitefinity_get_config_section("ContentViewConfig")` died with `MCP error -32000: Connection closed`. The request itself was fine — HTTP 200 in 12 seconds — but the response was **78,805,879 bytes across 375,544 entries**, which then roughly doubled through indented re-serialization before being escaped into a single JSON-RPC stdout frame. The stdio transport does not degrade gracefully at that size; it drops the connection, and the caller gets no indication of which tool was responsible.

The amplification is the interesting part: `ContentViewConfig.config` on disk is only **153 KB**, because the file stores just the deltas. `Config.Get(sectionType)` returns the fully defaults-merged object graph, and the walker emitted every declared property of every nested element whether or not anyone had ever set it — **58% of entries had an empty value**, and 27% of paths were validator scaffolding like `…fields[clientCacheProfileElement].profileChoiceFieldDefinition.validator.usSocialSecurityNumberViolationMessage`.

### Fixed

- **`sitefinity_get_config_section` returns overrides only by default.** The plugin now prunes defaults using the config model's own metadata rather than guessing: `ConfigElement.Source` (`NotSet | Default | FileSystem | Database | Import`) prunes whole default-sourced subtrees, `ConfigProperty.DefaultValue` drops leaves still holding their declared default, and `ConfigProperty.SkipOnExport` drops values Sitefinity itself excludes from an export. This collapses a section back toward what a human actually changed — which is also the view you want when debugging. Only an explicit `Default` prunes; `NotSet` keeps walking, so a Sitefinity version that does not populate `Source` degrades to the per-leaf check instead of hiding real values. The section root is never pruned, so an untouched section still reports its shape.
- **The dump is bounded at the source.** Entries are capped (default 500, max 5000) *during* the walk, so the Sitefinity worker process no longer materializes 375k objects and a 79 MB string — a real memory spike on a live site, and worse on prod than dev.
- **Indentation is dropped on large results**, which was silently doubling the payload for no benefit to the reader.

### Added

- **`pathFilter` on `sitefinity_get_config_section`** — case-insensitive substring match on the entry path, e.g. `contentViewControls[NewsBackend]` or `smtp`. The single biggest lever on a large section.
- **`maxEntries`** — raise or lower the 500-entry cap (max 5000).
- **`includeDefaults`** — opt back into the full defaults-merged dump when you genuinely need unset values.
- **Honest truncation reporting.** The response carries `TotalCount` (true match count, counted past the cap), `ReturnedCount`, `Truncated`, and `DefaultsSkipped`, so "there are 4,210 of these" is distinguishable from "there are 12". Counting continues past the cap; only materialization stops.
- **`ConfigProperty.IsSecret` is now a redaction trigger** — the config model's own first-class secret marker, layered on top of the existing deny-list, path heuristics, `[SecretData]` attribute scan, and connection-string shape detection. Redaction remains unconditional, with no flag to reveal secrets in any environment.
- **A transport-level output limiter (`ToolOutputLimiter`), applied to every tool call.** Results over 250,000 characters are truncated with an explanation of what happened and what to narrow, instead of dropping the connection. Tools are still expected to bound their own output — this only ensures that failing to do so degrades into a readable result rather than a dead session. Override with `SITEFINITY_MCP_MAX_TOOL_OUTPUT_CHARS`.

### Changed

- **MCP SDK upgraded from `0.8.0-preview.1` to `2.2.0` (stable).** The only code change was the filter registration API: `AddCallToolFilter` now hangs off `WithRequestFilters(f => f.AddCallToolFilter(...))`. Verified end-to-end over stdio: initialize negotiates protocol `2025-06-18`, all 31 tools and the resource are discovered, and tool calls run through the API-key filter as before. The write tools already carry the modern `Destructive`/`Idempotent` annotations the current spec surfaces to clients.

### Upgrading

The plugin changed, so redeploy the plugin source into your Sitefinity project (`install-plugin.ps1`) and recycle the app pool. The MCP server picks up the client-side changes on restart. All new parameters are optional — but note the **default behaviour change**: `sitefinity_get_config_section` now returns overrides only. Pass `includeDefaults: true` (ideally with a `pathFilter`) for the previous full-graph view.

## [1.7.0] — 2026-07-07

Makes log search usable against large production log sets. A search over prod logs previously loaded every rolled `*.log` file fully into memory, collected every match with no cap, and serialized the whole result back — routinely blowing past the client's 30-second timeout before returning anything. Search is now bounded, streamed, and newest-first.

### Fixed

- **`sitefinity_search_logs` no longer times out on large logs.** The Sitefinity plugin's search streams each file line-by-line (flat memory regardless of file size), searches files **newest-first**, and **stops after a match cap** (default 200, max 1000) instead of scanning the entire rolled log set. A common pattern like a username now returns the most recent hits quickly instead of exhausting the request.
- **Search gets its own timeout.** `RemoteLogProvider` used a flat 30-second HTTP timeout for every call; search now gets a dedicated 120-second timeout so a legitimately larger scan can finish, while cheap metadata calls keep the tight 30s.

### Added

- **`fileName` parameter on `sitefinity_search_logs`** — restrict a search to a single file (e.g. `Error.log`) instead of every rolled `*.log`. The biggest single speed-up for a targeted production dig.
- **`maxMatches` parameter on `sitefinity_search_logs`** — override the default 200-match cap (up to 1000). The tool now reports when a result set was truncated at the cap, so you know to narrow the pattern or raise the limit.
- Matching request fields (`FileName`, `MaxMatches`) on the plugin's `POST /mcp/logs/search` endpoint.

### Upgrading

The plugin changed, so redeploy the plugin source into your Sitefinity project (`install-plugin.ps1`) and recycle the app for the server-side cap/streaming to take effect. The MCP server picks up the client-side changes (new parameters, longer search timeout) on restart. All new parameters are optional — existing callers are unaffected.

## [1.6.0] — 2026-07-03

Grows the bundled skill catalog to 16 and makes the repo installable through the open Agent Skills standard, so skills can be added and updated with a single `npx` command — no clone required.

### New skills

- **`sitefinity-adminapp-extensions`** — Extend the Sitefinity backend UI with Angular AdminApp extensions: custom field editors that override content-edit fields, NgModule registration, authenticated OData calls, dev server, and bundle deployment.
- **`sitefinity-best-practices`** — The read-this-first foundation for any Sitefinity task: establishes context, states the ground rules, verifies Sitefinity/.NET versions, and routes you to the right deep skill.
- **`sitefinity-servicestack-api`** — Build JSON/REST APIs inside a Sitefinity MVC site: ServiceStack services, `/RestApi` routes, role/identity security, and fixing the `DateTime` "Invalid Date" serialization trap.
- **`sitefinity-odata-services`** — Query native content types and Module Builder dynamic types via Sitefinity's built-in `/api/default` OData service with `$filter`/`$select`/`$expand` and per-type anonymous access — zero code.

### Improved skills

- **`sitefinity-designer-attributes`** / **`sitefinity-widget-expert`** — Corrected the `IndexRenderMode` namespace, clarified `[DataType(customDataType: KnownFieldTypes.CheckBox)]` usage, and flagged the `ExternalDataChoiceAttribute` custom-choice approach as an ASP.NET Core renderer-only extension point (MVC uses `[Choice(ServiceUrl = ...)]`).
- **`sitefinity-page-controls-map`** — Genericized examples so they no longer reference project-specific widget names, and documented that custom grid templates produce their own captions.
- **`sitefinity-toolbox-icons`** — Replaced a project-specific icon assignment table with guidance on tracking your own assignments; genericized the registration example.
- **`sitefinity-vue3-vite8-guide`** — Generalized the LinkModel-to-JSON section for any JS frontend and cross-linked the config-island pattern.

### Skills distribution

The repo is now installable via the open [Agent Skills](https://agentskills.io) standard — `npx skills add github:sitefinitysteve/SitefinityCommunity.Mcp` (all skills, a single skill, project or global) and `npx skills update` for updates, across Claude Code / Codex / Cursor / GitHub Copilot. README Step 8 was rewritten to lead with `npx skills` (with `install-skills.ps1` kept as the cloned-repo/offline fallback) and now documents the full 16-skill catalog.

## [1.5.0] — 2026-06-26

A read-heavy release that opens up Sitefinity configuration, permissions, and cross-site reference data — plus the first (carefully gated) write tools — and removes the last way a raw secret could ever leave the server.

### New tools

- **`sitefinity_list_config_sections`** — List the names of every registered Sitefinity configuration section (systemConfig, securityConfig, multisiteConfig, projectConfig, …) so you can discover a valid name before reading one.
- **`sitefinity_get_config_section`** — Flattened name/value dump of a single config section, with nested elements and dictionaries expressed as dotted/indexed paths. Credential-like values are **always** redacted (see *Security*).
- **`sitefinity_where_used`** — Reverse "where used" lookup across every page **and** template. Pass a Guid (content item / template id), a widget/controller type name (e.g. `ContentBlock`, `MvcControllerProxy`), or — with `kind=property` — any substring to find inside widget property values (a CSS class, URL, or snippet). A widget that lives on a template is expanded into the pages that ride that template (transitively through template inheritance), so the result shows what actually breaks if you change it. Each hit reports the host page/template, the matching widget (with its origin, placeholder, and the matched property/snippet), why it matched, and — for inherited hits — which template it came from. The kind is auto-detected and overridable. The safety check before deleting or refactoring a shared resource.
- **`sitefinity_get_permissions`** — Effective permissions on a page or content item, with the runtime grant/deny bitmasks decoded into real access (deny wins over grant) per principal. Surfaces the headline questions directly: **is it public** (the Everyone role can View), is it viewable by any authenticated user, does it **inherit** permissions and from which parent, and what each role can actually do (View, Modify, Delete, Create, ChangePermissions, …) across each permission set. Pass a page identifier (Guid, URL, or title), or a content item Guid plus its `typeFullName`.
- **`sitefinity_clear_cache`** *(write)* — Clear the `output` (default), `whole`, or a single `page`'s output cache to see widget/template changes without a full recycle.
- **`sitefinity_recycle_app`** *(write)* — Recycle the Sitefinity application so code, config, and binding changes take effect.

### New plugin endpoints

Exposed under `/RestApi/mcp/*` by new ServiceStack services (`McpConfigService`, `McpWhereUsedService`, `McpPermissionsService`, `McpMaintenanceService`):

- `GET /mcp/config` — registered configuration section names
- `GET /mcp/config/{SectionName}` — flattened, redacted section dump
- `GET /mcp/where-used` — reverse reference lookup
- `GET /mcp/permissions` — effective per-role permissions
- `POST /mcp/cache/clear` — clear cache *(write)*
- `POST /mcp/app/recycle` — recycle the application *(write)*

### Write-operation gating (opt-in, double-gated)

The two state-changing tools are the first write tools in the server and are refused unless **both** sides opt in:

1. **MCP server** — the target environment must set `"allowWriteOperations": true` in `sitefinity-mcp.json`. The check is prod-guarded (`EffectiveAllowWriteOperations`): any environment whose name starts with `prod` is always refused regardless of the flag, and the tool refuses before any network call when the flag is off.
2. **Sitefinity plugin** — the **Allow Write Operations** switch in Admin > Advanced > McpSettings must be on (default off). When it's off, `/mcp/cache/clear` and `/mcp/app/recycle` return HTTP 403.

### Removed — exposing secrets is no longer an option, anywhere

- **`allowRawSecrets` is gone entirely.** Secret redaction is now unconditional in every environment, including dev. Logs (`LocalLogProvider.ReadFileAsync` / `SearchAsync`), widget properties, form responses, config dumps, and content all run through the redactor with no flag to opt out. A raw secret in an LLM context is a leak — it can be logged, cached, or absorbed into model training data — so the server never emits one.

### Security

- Credential-like config values — keys, passwords, connection strings, tokens, and `[SecretData]`/encrypted properties — are redacted on the plugin side before transit and can never be revealed through `sitefinity_get_config_section`, in any environment.
- Write tools are double-gated (server flag + admin switch) and permanently disabled for prod-like environment names.

### Other changes

- The "where used" scan was reworked for comprehensive, whole-site coverage of pages and templates; its HTTP timeout was raised from 30s to 120s to accommodate the heavier full-site scan (including a cold app-pool start on a large site).
- Documentation (README, CLAUDE.md, AGENTS.md) updated for the new tools, endpoints, and the write-operation security model.
