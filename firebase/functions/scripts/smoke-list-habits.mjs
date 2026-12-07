#!/usr/bin/env node
/**
 * Live smoke: POST tools/call list_habits against the deployed MCP function.
 *
 * Usage:
 *   FIREBASE_ID_TOKEN=<token> npm run smoke:list-habits
 *   MCP_BEARER=onetap_mcp_… npm run smoke:list-habits
 *   FIREBASE_ID_TOKEN=<token> MCP_URL=https://... npm run smoke:list-habits
 *
 * Optional: SMOKE_ROUNDS=4 (default 4 consecutive calls must all succeed).
 * Prefer MCP_BEARER (dedicated token) when set; else FIREBASE_ID_TOKEN.
 */
const url =
  process.env.MCP_URL ??
  "https://us-central1-onetap-habits.cloudfunctions.net/mcp";
const token = process.env.MCP_BEARER || process.env.FIREBASE_ID_TOKEN;
const rounds = Number(process.env.SMOKE_ROUNDS ?? "4");

if (!token) {
  console.error("MCP_BEARER or FIREBASE_ID_TOKEN is required");
  process.exit(2);
}

async function callListHabits(id) {
  const response = await fetch(url, {
    method: "POST",
    headers: {
      Authorization: `Bearer ${token}`,
      "Content-Type": "application/json",
      Accept: "application/json, text/event-stream",
    },
    body: JSON.stringify({
      jsonrpc: "2.0",
      id,
      method: "tools/call",
      params: { name: "list_habits", arguments: {} },
    }),
  });

  const raw = await response.text();
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}: ${raw.slice(0, 500)}`);
  }
  if (raw.length === 0) {
    throw new Error("Empty response body (truncated or closed stream)");
  }

  let rpc;
  try {
    rpc = JSON.parse(raw);
  } catch (error) {
    throw new Error(
      `Incomplete/invalid JSON (${raw.length} bytes): ${error.message}\n${raw.slice(0, 200)}…`
    );
  }

  if (rpc.error) {
    throw new Error(`JSON-RPC error: ${JSON.stringify(rpc.error)}`);
  }
  if (!rpc.result?.content?.[0]?.text) {
    throw new Error(`Unexpected result shape: ${JSON.stringify(rpc).slice(0, 500)}`);
  }

  const payload = JSON.parse(rpc.result.content[0].text);
  if (!Array.isArray(payload.habits)) {
    throw new Error(`habits missing: ${JSON.stringify(payload).slice(0, 300)}`);
  }

  return {
    bytes: raw.length,
    contentType: response.headers.get("content-type") ?? "",
    habitCount: payload.habits.length,
  };
}

async function main() {
  console.log(`Smoke list_habits → ${url} (${rounds} rounds)`);
  for (let i = 1; i <= rounds; i++) {
    const result = await callListHabits(i);
    console.log(
      `  round ${i}: ok habits=${result.habitCount} bytes=${result.bytes} content-type=${result.contentType}`
    );
  }
  console.log("All rounds passed");
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
});
