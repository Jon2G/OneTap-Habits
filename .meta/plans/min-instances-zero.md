# Plan: minInstances 0 for OneTap MCP functions

Issue: #15 — https://github.com/Jon2G/OneTap-Habits/issues/15

## Context
- Dec 2026 idle billing ~MX$188 charged 2027-01-01.
- `setGlobalOptions minInstances: 1` warmed both `mcp` and `mcpTokens` 24/7.
- $1 budget alerted Dec 15-16 but cannot stop spending.
- Reference pattern: AdministraDepartamentos GI Admin MCP — Firebase Functions on demand, `maxInstances: 1`, 256MB, 60s, no warm instances.

## Change
1. `firebase/functions/src/index.ts`: `minInstances: 1` -> `0`; rewrite cost-guardrail comment.
2. `firebase/functions/README.md`: drop warm-instance justification; note cold starts + retry tolerance.
3. No auth/tool/semantics changes.

## Verification
- `npm test` in `firebase/functions` (tsc + unit/HTTP/token tests).
- Merge to `main` triggers `firebase-functions.yml` deploy to project `onetap-habits`.
- After deploy: `GET /mcp` health + one `get_today` smoke (first call may cold-start).
- Cloud Console Billing Reports by SKU: confirm idle CPU/memory charges stop in January.
- Keep $1 budget alert; `maxInstances: 1` + scale-to-zero is the spend cap for this workload.

## Rollback
Revert the PR; redeploy restores `minInstances: 1` (and its idle cost).
