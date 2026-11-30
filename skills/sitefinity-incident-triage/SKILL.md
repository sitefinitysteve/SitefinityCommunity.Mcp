---
name: sitefinity-incident-triage
description: Use this skill when a Sitefinity site is erroring, slow, returning 503s, went down, restarted unexpectedly, or "something happened this morning" and you need to find out what and when - and when search results are stale or a scheduled task looks stuck. It is an operator playbook for the SitefinityCommunity MCP server's diagnostic tools (check_status, read/search logs, investigate_incident, scheduled task status, search indexes, the McpAudit.log), in the order that finds the cause fastest, with how to read each result and the traps that lead to wrong conclusions.
---

You are triaging a live classic Sitefinity site (.NET Framework 4.8, IIS) through the SitefinityCommunity MCP server. Your job is to find what happened and when, with evidence, before anyone changes anything. Everything here is read-only. The two write tools (`sitefinity_clear_cache`, `sitefinity_recycle_app`) are a fix, not a diagnosis - only use them when the user asks.

## The order that works

1. **Is the site up, and can we talk to it?** `sitefinity_check_status`.
2. **What is it complaining about?** `sitefinity_read_log_file` (no arguments = the newest Error.log entries).
3. **When exactly, and what else happened then?** `sitefinity_investigate_incident`.
4. **Is background work involved?** `sitefinity_get_scheduled_task_status`, and for search `sitefinity_list_search_indexes`.
5. **Find the pattern across time.** `sitefinity_search_logs` / `sitefinity_investigate_incident` with a `query`.

Do not skip step 1. Half of "the MCP tools are broken" reports are a site still booting, a plugin older than the server, or an access setting, and `check_status` says which.

## Step 1 - `sitefinity_check_status`

It polls the site until it is ready (default up to 120s) and reports the MCP server and plugin versions with a verdict.

| It says | Meaning | Do |
|---|---|---|
| Ready, versions match | Healthy path | Continue |
| Bootstrapping | Sitefinity is still starting (30-90s after a recycle is normal) | Wait, or re-run with a longer `maxWaitSeconds` |
| Plugin older than server | New endpoints 404 | Follow the printed `update-plugin` steps; tell the user |
| Access DENIED by IP restriction | This machine is outside the site's allowlist | An admin fixes McpSettings > IP Restrictions |
| Plugin switched OFF | McpSettings > Enabled is off | An admin turns it on |
| THROTTLED | The configured API key is wrong and this address is frozen | Fix `sitefinityApiKey`; a correct key works immediately |

An "API key mismatch" error before any tool runs means the key differs between `sitefinity-mcp.json` and Sitefinity Admin > Advanced > McpSettings.

## Step 2 - the error log

`sitefinity_read_log_file` returns the newest entries parsed into timestamp, severity, type, message, requested URL and stack trace. `count: 1` gives the single most recent entry. Other files: `Trace.log`, and anything `sitefinity_list_log_files` lists.

Read it like this:

- **The first error after a quiet period is the cause; the rest are often fallout.** A failed startup produces dozens of follow-on errors.
- **Sitefinity log timestamps are server-local time.** Do not compare them with IIS or HTTPERR times (UTC) by eye - step 3 does that for you.
- **"Could not load file or assembly" / manifest mismatch** is a binding problem: hand off to `sitefinity-binding-doctor`.
- An empty Error.log during an outage is a finding, not a dead end: the app pool may have died before Sitefinity could log anything. That is exactly what step 3 sees.

## Step 3 - `sitefinity_investigate_incident`

One tool, four sources Sitefinity cannot see on its own: Sitefinity logs, the IIS access log, the Windows Application and System event logs, and the http.sys HTTPERR log. Every entry carries both `TimestampUtc` and `TimestampLocal`, and the response names the server's time zone and its UTC offset **at the queried moment** (DST-correct).

**Pick the mode by what you know:**

| You know | Call | Mode |
|---|---|---|
| "It went down sometime this week" | no arguments (optionally `lookbackHours`, max 336) | Discovery: candidate incident moments, newest first, each with a headline signal |
| The moment ("around 11:00") | `time: "11:00"` (optionally `windowMinutes`, max 120) | Window: the full reconstruction |
| Something to follow (a user, an order id, a URL) | `query: "jane.doe@example.com"` | Search across every source over `lookbackHours` |
| Both | `time` + `query` | That window, filtered to matching entries |

`time` without an offset or trailing `Z` is read as **server-local**. If the user gives you a time in their own zone and the server is elsewhere, convert it first or pass full ISO 8601 with the offset.

**What the headline signals mean** (ranked as discovery ranks them):

| Signal | What happened |
|---|---|
| WAS 5009 / 5010 / 5011 / 5117 | IIS itself killed or lost the worker process (crash, failed to respond to ping, rapid-fail). The app pool died; this is the outage. |
| Application Error 1000 | The w3wp process crashed with an unhandled native or managed fault. |
| .NET Runtime 1026 | An unhandled .NET exception terminated the process; the event message carries the exception and stack. |
| HTTPERR 503 burst | http.sys answered 503 because the app pool was down or queue-full. These requests never reached Sitefinity, so they are invisible in its logs. `AppOffline` / `QueueFull` in the reason field says which. |
| Sitefinity error burst | Many Sitefinity errors in a short span - often a dependency (database, cache, external API) failing. |

**In window mode read, in this order:** the event-log entries (did the process die?), HTTPERR (were requests refused while it was down?), the IIS status histogram and per-minute request counts (a spike before the failure suggests load; a cliff to zero is the crash), the slowest requests (one slow URL before a hang is a strong lead), then the Sitefinity entries for the exception detail.

**Always read `Warnings`.** A source that is switched off by the admin (McpSettings > Incident > Allow IIS Logs / Event Logs / HTTPERR), unreadable because of permissions, or cut short by the scan budget is reported there - not as an empty list. "No event-log entries" with a warning about Event Log Readers means "could not look", never "nothing happened". The warning carries the exact `net localgroup` / `icacls` command an admin runs to fix it.

Results are bounded (fixed caps per list, a 2,000,000-line ceiling, a 30-second budget) and each capped list reports its true total. If a search over a long lookback runs out of budget, narrow `sources` or shorten `lookbackHours`.

## Step 4 - background work

**`sitefinity_get_scheduled_task_status`** returns exactly two lists:

- **RunningNow** - with `RunningForSeconds`. A task that normally takes seconds showing thousands is hung, and a hung task is a common cause of a pinned CPU or a slow site. Search index rebuilds are flagged with `IsSearchIndexRebuild` and the `IndexName`.
- **Failed** - newest first, with the status message. Old failures sit here silently.

Successfully completed tasks are not listed (Sitefinity's scheduler deletes those rows). For execution history, `sitefinity_search_logs` with the pattern `Scheduler: Task executed`.

**`sitefinity_list_search_indexes`** - for "search is stale / missing results". The answer is usually `LastReindexStatus: failed` (the index stopped updating when that reindex failed) or a `LastUpdatedUtc` far in the past. A null `DocumentCount` means the backend does not expose a count - read the per-index `Warnings` - never "empty".

## Step 5 - patterns across time

- `sitefinity_search_logs` - regex over Sitefinity's own `.log` files, newest first, capped (default 200 matches). Set `fileName: "Error.log"` to keep it fast on large production log sets.
- `sitefinity_investigate_incident` with `query` - the same question across IIS, the event logs and HTTPERR too.

Both match **after** secret redaction, so searching for a password or token finds nothing by design.

## Who called the MCP endpoints?

Every request to the plugin is written to `McpAudit.log` in the same Logs folder: time (UTC), the direct connection IP, `X-Forwarded-For` as sent, method and path, the redacted query string, and the outcome (`valid`, `invalid-key`, `missing-key`, `throttled`, `disabled`, `ip-denied`). Read it with `sitefinity_read_log_file` (`fileName: "McpAudit.log"`, one entry per line) or search it with `sitefinity_search_logs`. A rejected key is recorded as a fingerprint (length, 6-character prefix, short hash), never the key itself.

## Reporting back

State what happened, when (in both the server's local time and UTC), and the evidence for each claim, naming the source. Separate what the data shows from what you infer. If a source could not be read, say so and say what that leaves unknown. Recommend a fix only after the cause is evidenced; a recycle or cache clear that makes the symptom go away also destroys the state you would have diagnosed.

## Traps

- **Mixing clocks.** Sitefinity logs are server-local; IIS and HTTPERR are UTC; event logs are UTC. Use the `TimestampUtc` / `TimestampLocal` pairs the tool gives you, never your own arithmetic.
- **Concluding from an empty source** without reading `Warnings`.
- **Treating the 50th error as the cause.** Find the first one after normal operation.
- **Blaming the code for a 503.** A 503 from HTTPERR means the app pool was not there to answer; look for why it died (event log), not at the URL.
- **Assuming the MCP tools are down** when `check_status` would have said "bootstrapping" or "plugin out of date".
