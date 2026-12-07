# Dedicated MCP token auth for OneTap-Habits

Issue: #12

## Goal

Replace refresh-token handling for the Muse connector with a dedicated, revocable MCP token, following the GI.Web approach, while investigating the Dec 7, 2026 14:27 CST `get_today` failure.

## Design

- Accept `Authorization: Bearer onetap_mcp_<random>` in addition to Firebase ID tokens.
- Generate at least 256 bits of randomness and show plaintext only once.
- Store only `SHA-256(token)` with owner UID, label, createdAt, and revokedAt.
- Derive UID only from the token record; never accept UID from tool arguments.
- Reject missing, malformed, or revoked tokens; never log plaintext.
- Add owner-only create/list/revoke management UI or equivalent flow.
- Harden Firestore rules so users can access only their own token metadata and cannot change ownership.

## Investigation

- Check server logs around Dec 7, 2026 14:27 CST.
- Determine whether the failure was auth, cold start, response flushing, or transport.
- Keep minInstances and response-completion safeguards from issue #10 unless logs prove another cause.

## Verification

- Auth tests: valid token, revoked token, malformed token, cross-user isolation.
- Tool tests for list_habits, get_today, log_completion, decrement_count, get_streak.
- Repeated get_today calls with complete HTTP responses.
- Update MCP documentation with creation, rotation, and revocation steps.
