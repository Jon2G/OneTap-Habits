import { initializeApp, getApps } from "firebase-admin/app";
import { getFirestore } from "firebase-admin/firestore";
import { setGlobalOptions } from "firebase-functions";
import { onRequest } from "firebase-functions/v2/https";
import { StreamableHTTPServerTransport } from "@modelcontextprotocol/sdk/server/streamableHttp.js";
import { FirestoreStore } from "./store";
import { createMcpServer } from "./server";
import { verifyCaller } from "./auth";

// Cost guardrails ("topes"): a single instance at most, scale to zero when
// idle, modest memory and a 60s timeout. Single-user usage stays inside the
// Blaze no-cost allowances (2M invocations/mo, 400k GB-seconds).
setGlobalOptions({
  region: "us-central1",
  maxInstances: 1,
  minInstances: 0,
  memory: "256MiB",
  timeoutSeconds: 60,
});

if (getApps().length === 0) {
  initializeApp();
}
const db = getFirestore();

// MCP server over Streamable HTTP, stateless: one fresh server per request,
// no session affinity — the right shape for a serverless function.
//   POST /mcp — the MCP endpoint (Authorization: Bearer <Firebase ID token>).
//   GET  /     — health check.
export const mcp = onRequest(async (req, res) => {
  if (req.method === "GET") {
    res.status(200).json({ status: "ok", service: "onetap-habits-mcp" });
    return;
  }
  if (req.method !== "POST") {
    res.status(405).json({ error: "Method not allowed" });
    return;
  }

  const caller = await verifyCaller(req);
  if ("error" in caller) {
    res.status(caller.error).json({ error: caller.message });
    return;
  }

  const store = new FirestoreStore(db, caller.uid);
  const server = createMcpServer(store);
  const transport = new StreamableHTTPServerTransport({
    sessionIdGenerator: undefined, // stateless mode
  });
  res.on("close", () => {
    transport.close().catch(() => undefined);
    server.close().catch(() => undefined);
  });
  try {
    await server.connect(transport);
    await transport.handleRequest(req, res, req.body);
  } catch (error) {
    if (!res.headersSent) {
      res.status(500).json({
        error: "Internal error",
        detail: error instanceof Error ? error.message : String(error),
      });
    }
  }
});
