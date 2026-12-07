#!/usr/bin/env node
/**
 * Owner-only MCP token management against the deployed mcpTokens function.
 *
 * Usage:
 *   FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:create [-- --label Muse]
 *   FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:list
 *   FIREBASE_ID_TOKEN=<idToken> npm run mcp-token:revoke -- --hash <64-hex>
 *
 * Create prints the plaintext token once to stdout. List never prints plaintext.
 */
const url =
  process.env.MCP_TOKENS_URL ??
  "https://us-central1-onetap-habits.cloudfunctions.net/mcpTokens";
const token = process.env.FIREBASE_ID_TOKEN;

if (!token) {
  console.error("FIREBASE_ID_TOKEN is required");
  process.exit(2);
}

function parseArgs(argv) {
  const out = { action: argv[0], label: "Muse", tokenHash: "" };
  for (let i = 1; i < argv.length; i++) {
    if (argv[i] === "--label" && argv[i + 1]) {
      out.label = argv[++i];
    } else if ((argv[i] === "--hash" || argv[i] === "--tokenHash") && argv[i + 1]) {
      out.tokenHash = argv[++i];
    }
  }
  return out;
}

async function post(body) {
  const response = await fetch(url, {
    method: "POST",
    headers: {
      Authorization: `Bearer ${token}`,
      "Content-Type": "application/json",
    },
    body: JSON.stringify(body),
  });
  const raw = await response.text();
  let json;
  try {
    json = JSON.parse(raw);
  } catch {
    throw new Error(`HTTP ${response.status}: ${raw.slice(0, 500)}`);
  }
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}: ${json.error ?? raw.slice(0, 300)}`);
  }
  return json;
}

async function main() {
  const args = parseArgs(process.argv.slice(2));
  if (!args.action || !["create", "list", "revoke"].includes(args.action)) {
    console.error("Usage: manage-mcp-tokens.mjs <create|list|revoke> [--label …] [--hash …]");
    process.exit(2);
  }

  if (args.action === "create") {
    const result = await post({ action: "create", label: args.label });
    console.log("Created MCP token (copy now — plaintext is not stored):");
    console.log(result.token);
    console.log(`tokenHash=${result.tokenHash}`);
    console.log(`label=${result.label}`);
    console.log(`createdAt=${result.createdAt}`);
    return;
  }

  if (args.action === "list") {
    const result = await post({ action: "list" });
    const tokens = result.tokens ?? [];
    if (tokens.length === 0) {
      console.log("No tokens");
      return;
    }
    for (const t of tokens) {
      const status = t.active ? "active" : "revoked";
      console.log(
        `${status}\t${t.tokenHashPrefix}…\t${t.label}\tcreated=${t.createdAt}\trevoked=${t.revokedAt ?? "-"}`
      );
      console.log(`  tokenHash=${t.tokenHash}`);
    }
    return;
  }

  if (!args.tokenHash) {
    console.error("revoke requires --hash <64-hex-sha256>");
    process.exit(2);
  }
  const result = await post({ action: "revoke", tokenHash: args.tokenHash });
  console.log(
    result.alreadyRevoked
      ? `Already revoked: ${result.tokenHash}`
      : `Revoked: ${result.tokenHash} at ${result.revokedAt}`
  );
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
});
