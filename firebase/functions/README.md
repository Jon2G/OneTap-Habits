# OneTap-Habits MCP — Firebase Cloud Function

MCP server for OneTap-Habits, published as a Firebase Cloud Function
(2nd gen) on the `onetap-habits` project. It talks to the app's real data in
Firestore (signed-in mode) — no local files, no `adb`, no force-stopping the
app.

- **Endpoint:** `POST https://us-central1-onetap-habits.cloudfunctions.net/mcp`
  (MCP Streamable HTTP, **stateless JSON response mode** — not SSE streams).
  Clients must still send `Accept: application/json, text/event-stream`.
  `GET /` is a health check.
- **Tools:** `list_habits`, `get_today`, `log_completion`, `decrement_count`,
  `get_streak` — same semantics as the app (daily target, schedule
  visibility, count floored at 0, one log entry per habit+date, count-0
  entries deleted).

## Auth

Every request must carry the caller's Firebase Auth ID token:

```http
Authorization: Bearer <Firebase ID token>
```

The function verifies the token with the Admin SDK and only serves UIDs on
the allowlist (`ALLOWED_UIDS`). Anything else gets 401 (missing/invalid
token) or 403 (UID not allowed). The UID comes from the verified token only —
never from the request body.

Get your UID in Firebase console → Authentication → Users → User UID, and
put it in `firebase/functions/.env` (gitignored):

```text
ALLOWED_UIDS=<your-uid>
```

ID tokens expire after 1 hour. Get a fresh one with the Firebase Auth REST
API (Identity Toolkit) — sign in with email/password, then refresh:

```bash
# Sign in (returns idToken + refreshToken)
curl -s "https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key=<WEB_API_KEY>" \
  -H 'Content-Type: application/json' \
  -d '{"email":"<you>@example.com","password":"<password>","returnSecureToken":true}'

# Refresh (returns a new idToken)
curl -s "https://securetoken.googleapis.com/v1/token?key=<WEB_API_KEY>" \
  -H 'Content-Type: application/x-www-form-urlencoded' \
  -d 'grant_type=refresh_token&refresh_token=<refreshToken>'
```

The web API key is in Firebase console → Project settings → General → Web
API Key (it is a public identifier, not a secret — but keep the refresh
token private). The MCP client must send a fresh token; wiring automatic
refresh into the client is still an open item (see the plan).

## MCP client config

```json
{
  "mcpServers": {
    "onetap-habits": {
      "url": "https://us-central1-onetap-habits.cloudfunctions.net/mcp",
      "headers": { "Authorization": "Bearer <Firebase ID token>" }
    }
  }
}
```

## Cost guardrails ("topes")

The project already runs on the **Blaze** plan (upgraded Nov 22, 2026 —
required to deploy Cloud Functions; Spark cannot deploy them). Blaze has no
monthly fee; the free allowances still apply (2M function invocations/month,
400k GB-seconds, Firestore 50k reads / 20k writes per day). A single user is
far below all of them, so the expected cost is $0.

What keeps it there:

- `maxInstances: 1`, `minInstances: 1`, `256 MB`, 60s timeout
  (`src/index.ts`, `setGlobalOptions`). Keeping one warm instance avoids
  cold-start connection drops on the hourly Muse `get_today` checker
  (see issue #10); cost is still a single 256Mi instance.
- A billing **budget + alert** in Google Cloud console — already set at
  **$1** (Nov 22, 2026). This is the tripwire: if usage ever blew past the
  free allowances it would bill instead of stopping, so check the alert if
  you ever get a billing email.
- The function only reads/writes `users/{your-uid}/habits` and
  `users/{your-uid}/logs`.

Blaze removes Spark's hard-stop protection: if usage ever blew past the
free allowances it would bill instead of stopping. The budget alert is the
tripwire — check it if you ever get a billing email.

## Local dev

```bash
cd firebase/functions
npm install
npm test        # tsc build + unit + tool + HTTP transport tests (no Firebase)
npm run serve   # Firebase emulator (functions only)
```

Deploy (or let the GitHub workflow do it on push to `main`):

```bash
firebase deploy --only functions --project onetap-habits
```

Live smoke after deploy (fresh Firebase ID token required; token is never printed):

```bash
FIREBASE_ID_TOKEN=<idToken> npm run smoke:list-habits
FIREBASE_ID_TOKEN=<idToken> npm run smoke:get-today
# optional: SMOKE_ROUNDS=4 MCP_URL=https://us-central1-onetap-habits.cloudfunctions.net/mcp
```

After deploy with `minInstances: 1`, hourly POSTs around `:27` should stay warm
(no `Starting new instance… AUTOSCALING` in Cloud Run system logs) and typically
finish under ~1s.

## Files

- `src/index.ts` — the `mcp` onRequest function (region, caps, routing, JSON response mode, structured request logs, finish-before-teardown).
- `src/server.ts` — the 5 MCP tools.
- `src/store.ts` — Firestore access (`users/{uid}/habits`, `users/{uid}/logs`).
- `src/semantics.ts` — pure habit rules (target, visibility, streak).
- `src/auth.ts` — ID-token verification + UID allowlist.
- `test/` — `node:test` suites (mocked store; no Firebase needed), including HTTP transport.
- `scripts/smoke-list-habits.mjs` — live `list_habits` completeness check against the deployed function.
- `scripts/smoke-get-today.mjs` — live `get_today` completeness check against the deployed function.
