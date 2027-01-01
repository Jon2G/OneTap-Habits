import { createHash } from "node:crypto";
import type { ServerResponse } from "node:http";
import { initializeApp, getApps } from "firebase-admin/app";
import { getFirestore } from "firebase-admin/firestore";
import { setGlobalOptions } from "firebase-functions";
import { logger } from "firebase-functions";
import { onRequest } from "firebase-functions/v2/https";
import { StreamableHTTPServerTransport } from "@modelcontextprotocol/sdk/server/streamableHttp.js";
import { FirestoreStore } from "./store";
import { createMcpServer } from "./server";
import { verifyCaller } from "./auth";
import { registerMcpTokensFunction } from "./mcpTokens";

// Cost guardrails ("topes"): no warm instances — the MCP is invoked on
// demand through Firebase Functions and scales to zero when idle, the same
// pattern as the AdministraDepartamentos MCP. A single instance at most,
// modest memory and a 60s timeout. Single-user usage stays inside the Blaze
// no-cost allowances (2M invocations/mo, 400k GB-seconds); minInstances: 1
// billed two idle 256Mi instances 24/7 (mcp + mcpTokens, Dec 2026).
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

function uidPrefix(uid: string): string {
  return createHash("sha256").update(uid).digest("hex").slice(0, 8);
}

function toolNameFromBody(body: unknown): string | undefined {
  if (!body || typeof body !== "object") return undefined;
  const msg = body as { method?: unknown; params?: { name?: unknown } };
  if (msg.method !== "tools/call") return undefined;
  const name = msg.params?.name;
  return typeof name === "string" ? name : undefined;
}

/** Wait until Node has flushed the response (or the socket already closed). */
function waitForResponseFinished(res: ServerResponse): Promise<void> {
  if (res.writableFinished) return Promise.resolve();
  return new Promise((resolve) => {
    const done = () => {
      res.off("finish", done);
      res.off("close", done);
      resolve();
    };
    res.once("finish", done);
    res.once("close", done);
    // finish may have fired between the check above and listener attach.
    if (res.writableFinished) done();
  });
}

/** Owner-only create/list/revoke for dedicated MCP tokens (Firebase ID token). */
export const mcpTokens = registerMcpTokensFunction(db);

// MCP server over Streamable HTTP, stateless: one fresh server per request,
// no session affinity — the right shape for a serverless function.
//   POST /mcp — MCP tools (Bearer Firebase ID token or onetap_mcp_…).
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

  const started = Date.now();
  const tool = toolNameFromBody(req.body);

  const caller = await verifyCaller(req);
  if ("error" in caller) {
    logger.warn("mcp.auth_rejected", {
      status: caller.error,
      tool,
      ms: Date.now() - started,
    });
    res.status(caller.error).json({ error: caller.message });
    return;
  }

  const uidHash = uidPrefix(caller.uid);
  logger.info("mcp.request_start", { tool, uidHash });

  const store = new FirestoreStore(db, caller.uid);
  const server = createMcpServer(store);
  // JSON response mode: Cloud Functions + SSE is unreliable for multi-KB
  // tools/call bodies (truncated mid-stream). Stateless request/response
  // fits this host; clients already Accept application/json + text/event-stream.
  const transport = new StreamableHTTPServerTransport({
    sessionIdGenerator: undefined, // stateless mode
    enableJsonResponse: true,
  });
  let requestError: string | undefined;
  try {
    await server.connect(transport);
    await transport.handleRequest(req, res, req.body);
  } catch (error) {
    requestError = error instanceof Error ? error.message : String(error);
    logger.error("mcp.handle_error", {
      tool,
      uidHash,
      headersSent: res.headersSent,
      detail: requestError,
      ms: Date.now() - started,
    });
    if (!res.headersSent) {
      res.status(500).json({
        error: "Internal error",
        detail: requestError,
      });
    }
  } finally {
    // handleRequest resolves when end() is called, before TCP flush. Wait so
    // teardown cannot race a still-flushing response (defensive; see #10).
    await waitForResponseFinished(res).catch(() => undefined);
    await transport.close().catch(() => undefined);
    await server.close().catch(() => undefined);
    logger.info("mcp.request_end", {
      tool,
      uidHash,
      headersSent: res.headersSent,
      statusCode: res.statusCode,
      error: requestError,
      ms: Date.now() - started,
    });
  }
});
