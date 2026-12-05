# Connector for OneTap-Habits — plan (v2: Cloud Function)

> Status: **Reworked to a Firebase Cloud Function — supersedes v1.**
> Repo: `Jon2G/OneTap-Habits` · branch: `feat/connector` (from `main`)
> Issue: [#5 — Add a connector for OneTap-Habits](https://github.com/Jon2G/OneTap-Habits/issues/5)
> PR: [#7](https://github.com/Jon2G/OneTap-Habits/pull/7) (draft)
> Reported by Jonathan, 2026-11-20. Rework approved by Jonathan, 2026-11-22
> ("Sí, Blaze con topes"). Blaze upgrade + $1 billing budget done 2026-11-22
> — deployment is unblocked; the only remaining console step is the
> `MCP_ALLOWED_UIDS` GitHub secret.

## 0. Why v2 — v1 was rejected

v1 (Python stdio MCP reading the app's local `guest_data.json` via `adb pull`
/ `adb push`) was rejected by Jonathan on 2026-11-22: "no nos sirve así".
It only covered guest mode, needed a rooted-phone file dance, and forced the
app to be stopped before pushing changes back. The v1 files were removed
from the branch; a short note is kept here so the decision isn't relitigated.

v2 publishes the MCP as a Firebase Cloud Function (Blaze) that talks to the
app's real data in Firestore (signed-in mode): no local files, no `adb`,
no force-stops, reachable from anywhere with a valid Firebase ID token.

## 1. Goal

Let Muse work with the OneTap-Habits app directly: list habits, see today's
progress, log completions, decrement counts, and check streaks — against the
same Firestore data the signed-in app uses, at $0 for a single user.

## 2. Current state (verified from the repo, 2026-11-22)

- **Stack:** .NET 9 MAUI (`src/OneTapHabits.csproj`), Android (+ iOS/Windows
  targets). Firebase Auth + Firestore, project `onetap-habits`
  (see `.meta/plans/free-tier-firebase.md`).
- **Firestore data model** (from `HabitFirestoreDto`, `LogFirestoreDto`,
  `CloudSnapshotFetcher`, `LogService`, `HabitLogDocumentId`):
  - Habits: `users/{uid}/habits/{habitId}` — snake_case fields: `name`,
    `color_hex`, `show_in_widget`, `target_days` (List<int>, .NET DayOfWeek:
    Sunday=0..Saturday=6), `schedule_mode` (0 = SpecificDays, 1 =
    TimesPerWeek), `times_per_week`, `times_per_day`, `sort_order`,
    `reminder_enabled`, `reminder_time` ("HH:mm" or null), `created_at`
    (ISO-8601), `is_active`. Only `is_active` habits with a valid name are
    listed by the app.
  - Logs: `users/{uid}/logs/{yyyy-MM-dd}_{habitId}` — fields `habit_id`,
    `date` ("yyyy-MM-dd"), `is_completed`, `count`. `ResolveCount()`:
    `count > 0 ? count : is_completed ? 1 : 0`. A log entry with count 0
    does not exist: decrementing to 0 deletes the doc
    (`LogService.DecrementCountAsync` → `QueueCloudDelete`); incrementing
    upserts (`QueueCloudUpsert`).
  - Daily target = `TimesPerDay` (clamped 1..10) for SpecificDays habits,
    else 1 (`HabitDailyTargetHelper`). A day is complete when
    `count >= dailyTarget`. SpecificDays habits are visible only on their
    `TargetDays`; TimesPerWeek habits are always visible
    (`HabitScheduleHelper`). Streak lookback is 400 days
    (`TodayViewModel.StreakLookbackDays`).
  - Firestore rules (`firebase/firestore.rules`): a user can only read/write
    under their own `users/{uid}/**`.
- **Blaze prerequisite (verified Nov 22, 2026):** Cloud Functions **cannot**
  be deployed on the Spark plan — Firebase requires Blaze (pay-as-you-go,
  card on file). The widely quoted "2M invocations/month free" is a Blaze
  no-cost allowance, not a Spark quota. Blaze has no monthly fee and keeps
  the free allowances (2M function invocations/month, 400k GB-seconds,
  200k CPU-seconds, 5 GB egress; Firestore 50k reads / 20k writes per day).
  At single-user usage the cost is $0. Blaze removes Spark's hard-stop
  protection, hence the budget alert + `maxInstances: 1` below.
- **Deploy pattern:** the repo already deploys Firestore rules from
  `.github/workflows/firebase-deploy.yml` (push to `main`, paths
  `firebase/**`, `FIREBASE_TOKEN` secret, `firebase deploy --only
  firestore --project onetap-habits`). The new functions workflow must
  coexist with it, not replace it.
- **Reference pattern:** AdministraDepartamentos
  (`.github/workflows/firebaseFunctions.yml`, branch `develop`) uses
  `jsryudev/deploy-firebase-functions@v20.0.1` with `FIREBASE_TOKEN`,
  `FIREBASE_PROJECT`, `FUNCTIONS_DIR`. Verified from the action's source
  (v20.0.1 `entrypoint.sh`): it runs `npm install` in `FUNCTIONS_DIR` and
  then `firebase deploy --only functions` — i.e. every function in the
  directory. With a single function (`mcp`) that is the same as deploying
  only the changed one; if more functions are added later they redeploy
  together.

## 3. Design (v2, implemented)

### 3.1 Data flow

```text
Muse <--HTTPS/MCP--> Cloud Function `mcp` (us-central1, 2nd gen)
                           |  Authorization: Bearer <Firebase ID token>
                           |  verifyIdToken + UID allowlist
                           v
                      Firestore (Admin SDK)
                      users/{uid}/habits + users/{uid}/logs
```

- The function is the only new cloud piece. No Storage, no new database,
  no third-party API. The app is untouched (`src/` unchanged).
- The MCP endpoint is a single `onRequest` function, `POST /mcp`, using the
  MCP TypeScript SDK's `StreamableHTTPServerTransport` in **stateless** mode
  (`sessionIdGenerator: undefined`): one fresh server per request, no
  session affinity — the right shape for a serverless function. `GET /`
  is a health check.
- Writes are transactional (`runTransaction`): increment/decrement read the
  habit doc (must exist and be active) and the log doc, then set or delete
  — two quick taps cannot lose an increment.
- Reads use doc-ID range queries (`orderBy(documentId)`,
  `startAt("yyyy-MM-dd_")` / `endAt("yyyy-MM-dd_\uF8FF")`) so `get_today`
  and `get_streak` only scan the days they need; no composite index.

### 3.2 Files

| File | What it is |
|---|---|
| `firebase/functions/package.json` | Deps + scripts (`build`, `test`, `deploy`) |
| `firebase/functions/tsconfig.json` | Strict TS config (CommonJS, Node 20) |
| `firebase/functions/src/index.ts` | The `mcp` function: region, caps, routing, per-request transport |
| `firebase/functions/src/server.ts` | The 5 MCP tools |
| `firebase/functions/src/store.ts` | Firestore access (`users/{uid}/habits`, `users/{uid}/logs`) |
| `firebase/functions/src/semantics.ts` | Pure habit rules (target, visibility, streak) |
| `firebase/functions/src/auth.ts` | ID-token verification + UID allowlist |
| `firebase/functions/test/` | `node:test` suites (mocked store; no Firebase needed) |
| `firebase/functions/README.md` | Setup, endpoint, auth, client config, costs |
| `firebase/functions/.env.example` | `ALLOWED_UIDS` template (`.env` itself is gitignored) |
| `firebase/firebase.json` | Added `functions` section (source `functions`, predeploy `npm run build`) |
| `.github/workflows/firebase-functions.yml` | Deploy on push to `main` + manual dispatch |

No `package-lock.json` is committed: the action runs `npm install` (not
`npm ci`), so no lockfile is required. Add one later from a machine with
direct git access if reproducible installs are wanted.

### 3.3 Tools

| Tool | What it does | App semantics mirrored |
|---|---|---|
| `list_habits` | Active habits (optionally incl. inactive), sort order then name | `HabitService.OrderHabits`, `CloudSnapshotFetcher.FetchHabitsAsync` |
| `get_today` | Habits scheduled for a date (default today, America/Mexico_City) with count, daily target, completed | `HabitScheduleHelper.IsVisibleOnDate`, `LogService.GetCountMapForDateAsync` |
| `log_completion` | Count +1 for a habit+date (transactional) | `LogService.IncrementCountAsync` |
| `decrement_count` | Count −1, floored at 0; reaching 0 deletes the log doc | `LogService.DecrementCountAsync` |
| `get_streak` | Consecutive scheduled days meeting the daily target, ending at the most recent completed scheduled day on/before the date | "Completed day = count >= daily target"; lookback 400 days; unscheduled days neither count nor break the streak |

Habits are addressed by **id or exact name** (case-insensitive); ambiguous
or unknown references return a tool error naming the problem, never a crash.

### 3.4 Auth / secrets

- **Caller auth:** `Authorization: Bearer <Firebase ID token>`, verified
  with `admin.auth().verifyIdToken` on every request. The UID used for all
  Firestore paths comes from the verified token only, never from the body.
- **Allowlist:** `ALLOWED_UIDS` (comma-separated), read from
  `firebase/functions/.env` at deploy time. Empty = deny everyone (fail
  closed). Jonathan is the only user; his UID is in Firebase console →
  Authentication → Users. In CI, the workflow writes `.env` from the
  `MCP_ALLOWED_UIDS` GitHub secret.
- **No secrets in code or in the repo.** No service-account key is committed;
  the function uses its default service account (Admin SDK). `google-services.json`
  stays gitignored; the function never reads it.

### 3.5 Cost guardrails ("topes")

In `src/index.ts` (`setGlobalOptions`): `region: "us-central1"`,
`maxInstances: 1`, `minInstances: 0`, `memory: "256MiB"`,
`timeoutSeconds: 60`. Expected cost at single-user usage: **$0**.

Jonathan's console steps — mostly done (2026-11-22):

1. **Upgrade the project to Blaze** — ✅ done 2026-11-22 (card on file).
   No monthly fee; free allowances continue.
2. **Billing budget + alert** — ✅ done 2026-11-22: **$1 budget** with
   alert thresholds in Google Cloud console → Billing → Budgets & alerts.
   This is the tripwire, since Blaze bills overage instead of stopping.
3. **GitHub secrets** (repo Settings → Secrets → Actions):
   - `FIREBASE_TOKEN` — ✅ confirmed to exist (used by
     `firebase-deploy.yml`); the new workflow reuses it.
   - `MCP_ALLOWED_UIDS` — ⏳ still to add: his Firebase Auth UID (the
     workflow writes it to `firebase/functions/.env` at deploy time).

### 3.6 Deploy

- **Automatic:** push to `main` touching `firebase/functions/**` (or the
  workflow file itself) runs `.github/workflows/firebase-functions.yml`
  (`jsryudev/deploy-firebase-functions@v20.0.1`, same action as GI Admin),
  which runs `npm install` + `firebase deploy --only functions` — all
  functions in the directory (today just `mcp`). `workflow_dispatch` runs
  it manually. It coexists with the existing `firebase-deploy.yml`
  (Firestore rules) — both run on the same push, on different `--only`
  targets.
- **Manual:** `cd firebase/functions && npm run deploy`
  (`firebase deploy --only functions --project onetap-habits`).
- First deploy creates the function at
  `https://us-central1-onetap-habits.cloudfunctions.net/mcp`. Verify with
  `GET /` (health check) and a `POST /mcp` with a valid ID token.

### 3.7 $0 verification

- One function, `maxInstances: 1`, scale-to-zero. A handful of MCP calls a
  day is a few invocations and a few dozen Firestore reads/writes — orders
  of magnitude below 2M invocations/month and 50k reads / 20k writes per day.
- No new service besides the function itself; the app's Firestore usage is
  unchanged (the function replaces the app's own sync reads, it does not
  add a sync loop).

## 4. Done When

- [x] Plan rewritten for v2 (this file); v1 files removed from the branch.
- [x] `firebase/functions/` implements the `mcp` function (2nd gen, TS,
      MCP Streamable HTTP stateless) with the 5 tools above against Firestore.
- [x] Auth: ID-token verification + UID allowlist on every request; no
      secrets in code.
- [x] Guardrails: `maxInstances: 1`, `minInstances: 0`, 256 MB, 60s timeout.
- [x] `npm test` passes locally (tsc build + semantics + tool tests over a
      mocked store; no Firebase needed).
- [x] Workflow `.github/workflows/firebase-functions.yml` (same action as
      GI Admin) deploys the functions on push to `main` + manual dispatch;
      coexists with `firebase-deploy.yml`.
- [x] Blaze upgrade + $1 billing budget done (2026-11-22); `FIREBASE_TOKEN`
      confirmed to exist.
- [ ] `MCP_ALLOWED_UIDS` GitHub secret still to add (his Firebase Auth UID).
- [ ] First deploy runs from `main` (or manually); `GET /` returns ok and a
      `POST /mcp` with a valid ID token lists habits.
- [ ] Jonathan reviews the draft PR.

## 5. Risks / open questions

- **ID-token refresh on the client.** ID tokens expire after 1 hour. The
  function only verifies; the MCP client must present a fresh token (see
  `firebase/functions/README.md` for the refresh-token exchange). Wiring
  automatic refresh into Muse's connector config is still open — the
  function side is done, the client side is not.
- **Cold starts.** `minInstances: 0` means the first call after idle takes a
  few seconds. Acceptable for a personal assistant; raising
  `minInstances` would bill, so it stays 0.
- **No live deploy or emulator run from here.** The function was typechecked
  and unit-tested locally, but not deployed and not run against the Firestore
  emulator (no emulator/Java in this environment). The first deploy + live
  `POST /mcp` check is the remaining verification.
- **The deploy action redeploys all functions in the directory**
  (verified from its `entrypoint.sh`); with one function this is a
  non-issue, but adding a second function later means both redeploy
  together. Confirm from the first workflow run's log that `mcp` deploys
  cleanly.
- **Guest mode is out of scope for v2.** The function serves signed-in
  Firestore data. Guest-mode habits (local `guest_data.json`) are not
  reachable from a Cloud Function — that was the v1 approach, rejected.
