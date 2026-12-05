# Plan: Fix truncated `list_habits` MCP responses (issue #9)

## Context

- Issue: [#9](https://github.com/Jon2G/OneTap-Habits/issues/9) — `tools/call` `list_habits` against the deployed MCP function (`us-central1-onetap-habits.cloudfunctions.net/mcp`) sometimes returns a truncated SSE stream: the `data:` event stops mid-JSON and the connection closes, so the client raises `IncompleteRead` and cannot parse the habit list.
- Observed Dec 5, 2026, live, with a valid Firebase ID token: 1 of 4 calls delivered 0 bytes of event data, 2 delivered most of the ~3.9 KB payload then cut off (one at ~3,553 of ~3,923 bytes), 1 partial. `tools/list` and `tools/call` `get_today` returned complete responses in the same session.
- The server rejects `Accept: application/json` alone with HTTP 406, so clients cannot work around it by asking for plain JSON.
- Deployed function: `mcp` (PR #7, merged Dec 5, 2026), Blaze, maxInstances 1, 256 MB.
- Owner note: Cursor builds the code; Muse only connects to the MCP. This plan is for implementation in Cursor.

## Investigation (do first, in this order)

1. **Reproduce locally against the deployed function.** Use a streaming client (read the SSE `data:` event incrementally, don't rely on a single `read()`): call `list_habits` 5–10 times and record how many return complete JSON vs truncated, and where the cut happens. Compare with `get_today` and `tools/list`.
2. **Check the transport lifecycle in `Firebase/functions/src/index.ts`.** The `res.on("close")` handler calls `transport.close()` and `server.close()`. Determine whether `close` can fire while the SSE response is still flushing (e.g. the Functions framework considers the handler done, or the client/proxy closes the read side), which would kill the stream mid-payload.
3. **Check the SDK behavior.** Note the `@modelcontextprotocol/sdk` version and how `StreamableHTTPServerTransport` in stateless mode (no `sessionIdGenerator`) sends and ends the response. Confirm whether it ends the SSE stream with a clean terminator or leaves the connection open for the framework to tear down.
4. **Check the function logs** (`firebase functions:log --only mcp`) for the truncated calls: any error, timeout, or early termination around the same timestamps.
5. **Rule out payload size as the trigger.** `list_habits` is the largest response (~3.9 KB); `get_today` (~4 KB) usually completes, so size alone is not the whole story — record exact byte counts per call.

## Candidate fixes (pick after investigation)

- **A. Fix the response lifecycle (most likely).** Make the handler await the full response flush before closing the transport/server — e.g. only close on `res` `finish`, not `close`, and ensure `transport.handleRequest` resolves after the SSE stream is fully written and ended.
- **B. Reduce the `list_habits` payload.** Return a compact habit summary (id, name, emoji, dailyTarget, isActive) instead of the full habit objects; keep the full shape behind a flag if the app needs it. Smaller responses are less likely to hit the truncation, but this is a mitigation, not a root-cause fix.
- **C. Harden the client contract.** Document that clients must read the SSE stream incrementally and retry `list_habits` on a truncated stream; add a server-side regression check (below) so a future deploy can't regress silently.

## Regression check (required)

Add a check that runs after every deploy of the `mcp` function (CI or a manual script): with a valid Firebase ID token, call `tools/list`, `tools/call` `list_habits`, and `tools/call` `get_today` against the deployed URL and assert each returns complete, parseable JSON. Fail the check on any truncated stream.

## Done When

- [ ] `list_habits` returns complete, parseable JSON in 10 consecutive live calls against the deployed function.
- [ ] `get_today` and `tools/list` still return complete responses.
- [ ] The regression check exists and passes against the deployed function.
- [ ] No secrets or tokens are committed (test script reads the token from the environment / a local 0600 file, never from the repo).
