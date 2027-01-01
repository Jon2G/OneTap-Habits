# OneTap-Habits MCP — Firebase Cloud Function

MCP server for OneTap-Habits, published as a Firebase Cloud Function
(2nd gen) on the `onetap-habits` project. It talks to the app's real data in
Firestore (signed-in mode) — no local files, no `adb`, no force-stopping the
app.

- **Endpoint:** `POST https://us-central1-onetap-habits.cloudfunctions.net/mcp`
  (MCP Streamable HTTP, **stateless JSON response mode** — not SSE streams).
  Clients must still send `Accept: application/json, text/event-stream`.
  `GET /` is a health check.
- **Token management:** `POST https://us-central1-onetap-habits.cloudfunctions.net/mcpTokens`
  (create / list / revoke dedicated tokens; Firebase ID token required).
- **Tools:** `list_habits`, `get_today`, `log_completion`, `decrement_count`,
  `get_streak` — same semantics as the app (daily target, schedule
  visibility, count floored at 0, one log entry per habit+date, count-0
  entries deleted).

## Auth

Two bearer credentials are accepted on `/mcp`:

1. **Dedicated MCP token** (preferred for Muse / hourly checkers):
   `Authorization: Bearer onetap_mcp_…`
2. **Firebase Auth ID token** (still supported):
   `Authorization: Bearer <Firebase ID token>`

Both paths require the resolved UID to be on `ALLOWED_UIDS` (fail closed).
The UID comes only from the verified credential (ID token or
`McpTokens/{sha256}` document) — never from tool arguments. Token plaintext
is never logged.

### Dedicated tokens (`onetap_mcp_…`)

- Generated with ≥256 bits of randomness (`onetap_mcp_` + base64url).
- Server stores only `SHA-256(plaintext)` as the Firestore doc id under
  `McpTokens/{hash}` with `UId`, `label`, `createdAt`, `revokedAt`.
- Soft-revoke sets `revokedAt`; documents are never deleted.
- Rotate: create a new token → update Muse → confirm → revoke the old hash.

Create / list / revoke (owner-only; needs a **Firebase ID token**, not an MCP
token):

```bash
cd firebase/functions
FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:create -- --label Muse
# prints plaintext once — copy it now

FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:list
FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:revoke -- --hash <64-hex-sha256>
```

### Firebase ID tokens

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
API Key (public identifier — keep the refresh token private).

Allowlist UIDs in `firebase/functions/.env` (gitignored) or via the
`MCP_ALLOWED_UIDS` GitHub secret:

```text
ALLOWED_UIDS=<your-uid>
```

## MCP client config

Prefer a dedicated token for long-lived clients (no hourly refresh):

```json
{
  "mcpServers": {
    "onetap-habits": {
      "url": "https://us-central1-onetap-habits.cloudfunctions.net/mcp",
      "headers": { "Authorization": "Bearer onetap_mcp_…" }
    }
  }
}
```

Firebase ID tokens still work the same way with `Authorization: Bearer <idToken>`.

## Drop investigation note (issue #12)

On 2026-12-07 14:27 CST, Muse reported `get_today` failure while Cloud Run
logged HTTP **200**, warm latency (~0.1–0.4s), full `responseSize`, and
`mcp.request_end` with `headersSent: true` — same client/GFE disagreement as
issue #10. Dedicated tokens remove ID-token refresh friction; they do **not**
by themselves fix intermittent transport drops. Keep JSON response mode and finish-before-teardown;
`minInstances` is 0 (see Cost guardrails), so first calls after idle cold-start.

## Cost guardrails ("topes")

The project already runs on the **Blaze** plan (upgraded Nov 22, 2026 —
required to deploy Cloud Functions; Spark cannot deploy them). Blaze has no
monthly fee; the free allowances still apply (2M function invocations/month,
400k GB-seconds, Firestore 50k reads / 20k writes per day). A single user is
far below all of them, so the expected cost is $0.

What keeps it there:

- `maxInstances: 1`, `minInstances: 0`, `256 MB`, 60s timeout
  (`src/index.ts`, `setGlobalOptions`). No warm instances: the MCP is
  invoked on demand and scales to zero when idle, like the
  AdministraDepartamentos MCP. `minInstances: 1` kept both `mcp` and
  `mcpTokens` warm 24/7 and billed ~MX$188 of idle CPU/memory for
  December 2026, so cold starts on the first call after idle are accepted
  and clients should retry them.
- A billing **budget + alert** in Google Cloud console — already set at
  **$1** (Nov 22, 2026). This is the tripwire: if usage ever blew past the
  free allowances it would bill instead of stopping, so check the alert if
  you ever get a billing email.
- The function only reads/writes `users/{your-uid}/habits` and
  `users/{your-uid}/logs` (plus `McpTokens` for auth metadata).

Blaze removes Spark's hard-stop protection: if usage ever blew past the
free allowances it would bill instead of stopping. The budget alert is the
tripwire — check it if you ever get a billing email.

## Local dev

```bash
cd firebase/functions
npm install
npm test        # tsc build + unit + tool + HTTP + MCP token tests (no Firebase)
npm run serve   # Firebase emulator (functions only)
```

Deploy (or let the GitHub workflow do it on push to `main`):

```bash
firebase deploy --only functions,firestore:rules --project onetap-habits
```

Live smoke after deploy (credentials are never printed):

```bash
# With dedicated MCP token (preferred)
MCP_BEARER=onetap_mcp_… npm run smoke:get-today
MCP_BEARER=onetap_mcp_… npm run smoke:list-habits

# Or with a fresh Firebase ID token
FIREBASE_ID_TOKEN=<idToken> npm run smoke:get-today
# optional: SMOKE_ROUNDS=4 MCP_URL=https://us-central1-onetap-habits.cloudfunctions.net/mcp
```

After deploy, the first call after idle cold-starts; hourly POSTs around `:27` should stay warm
(no `Starting new instance… AUTOSCALING` in Cloud Run system logs) and typically
finish under ~1s.

## Files

- `src/index.ts` — `mcp` + `mcpTokens` exports (caps, routing, JSON mode, structured logs, finish-before-teardown).
- `src/mcpTokens.ts` — owner-only create/list/revoke for dedicated tokens.
- `src/server.ts` — the 5 MCP tools.
- `src/store.ts` — Firestore access (`users/{uid}/habits`, `users/{uid}/logs`).
- `src/semantics.ts` — pure habit rules (target, visibility, streak).
- `src/auth.ts` — Firebase ID token + `onetap_mcp_…` verification + UID allowlist.
- `../firestore.rules` — `users/{uid}/**` plus `McpTokens/{hash}` owner rules.
- `test/` — `node:test` suites (mocked store / injectable auth; no Firebase needed).
- `scripts/manage-mcp-tokens.mjs` — create/list/revoke against the deployed `mcpTokens` function.
- `scripts/smoke-list-habits.mjs` / `scripts/smoke-get-today.mjs` — live completeness checks (`MCP_BEARER` or `FIREBASE_ID_TOKEN`).
