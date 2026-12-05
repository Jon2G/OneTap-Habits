const test = require("node:test");
const assert = require("node:assert/strict");
const http = require("node:http");
const { StreamableHTTPServerTransport } = require("@modelcontextprotocol/sdk/server/streamableHttp.js");
const { createMcpServer } = require("../lib/server.js");

function makeLargeStore(count = 12) {
  const habits = Array.from({ length: count }, (_, i) => ({
    id: `habit-${String(i).padStart(2, "0")}`,
    name: `Habit ${i} with a longer display name for payload bulk`,
    emoji: "💊",
    description: `Description line ${i}: ${"x".repeat(60)}`,
    colorHex: "#14B8A6",
    showInWidget: true,
    targetDays: [1, 2, 3, 4, 5, 6, 7],
    scheduleMode: 0,
    timesPerWeek: 1,
    timesPerDay: 1,
    sortOrder: i,
    reminderEnabled: false,
    reminderTime: null,
    createdAt: "2026-01-01T00:00:00.000Z",
    isActive: true,
  }));

  return {
    async listHabits(includeInactive) {
      return habits.filter((h) => includeInactive || h.isActive);
    },
    async getLogCountsForDate() {
      return new Map();
    },
    async getLogCountsInRange() {
      return new Map();
    },
    async adjustCount() {
      return 0;
    },
  };
}

function startMcpHttpServer(store) {
  const server = http.createServer(async (req, res) => {
    if (req.method !== "POST") {
      res.writeHead(405, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ error: "Method not allowed" }));
      return;
    }

    const chunks = [];
    for await (const chunk of req) {
      chunks.push(chunk);
    }
    let body;
    try {
      body = JSON.parse(Buffer.concat(chunks).toString("utf8"));
    } catch {
      res.writeHead(400, { "Content-Type": "application/json" });
      res.end(JSON.stringify({ error: "Invalid JSON" }));
      return;
    }

    const mcp = createMcpServer(store);
    const transport = new StreamableHTTPServerTransport({
      sessionIdGenerator: undefined,
      enableJsonResponse: true,
    });
    try {
      await mcp.connect(transport);
      await transport.handleRequest(req, res, body);
    } catch (error) {
      if (!res.headersSent) {
        res.writeHead(500, { "Content-Type": "application/json" });
        res.end(
          JSON.stringify({
            error: "Internal error",
            detail: error instanceof Error ? error.message : String(error),
          })
        );
      }
    } finally {
      await transport.close().catch(() => undefined);
      await mcp.close().catch(() => undefined);
    }
  });

  return new Promise((resolve) => {
    server.listen(0, "127.0.0.1", () => {
      const { port } = server.address();
      resolve({
        server,
        url: `http://127.0.0.1:${port}/`,
      });
    });
  });
}

async function postJsonRpc(url, message) {
  const response = await fetch(url, {
    method: "POST",
    headers: {
      "Content-Type": "application/json",
      Accept: "application/json, text/event-stream",
    },
    body: JSON.stringify(message),
  });
  const raw = await response.text();
  return { response, raw };
}

test("HTTP JSON transport returns complete multi-KB list_habits body", async () => {
  const habitCount = 12;
  const { server, url } = await startMcpHttpServer(makeLargeStore(habitCount));
  try {
    const { response, raw } = await postJsonRpc(url, {
      jsonrpc: "2.0",
      id: 1,
      method: "tools/call",
      params: { name: "list_habits", arguments: {} },
    });

    assert.equal(response.status, 200, `status ${response.status}: ${raw}`);
    const contentType = response.headers.get("content-type") ?? "";
    assert.match(contentType, /application\/json/i, `content-type: ${contentType}`);

    // Must be fully buffered JSON — truncated SSE would fail parse or cut mid-object.
    assert.ok(raw.length > 2000, `expected multi-KB body, got ${raw.length} bytes`);
    const rpc = JSON.parse(raw);
    assert.equal(rpc.jsonrpc, "2.0");
    assert.equal(rpc.id, 1);
    assert.equal(rpc.error, undefined, `rpc error: ${JSON.stringify(rpc.error)}`);
    assert.ok(rpc.result, "missing result");
    assert.equal(rpc.result.isError, undefined, JSON.stringify(rpc.result));

    const payload = JSON.parse(rpc.result.content[0].text);
    assert.equal(payload.habits.length, habitCount);
    assert.equal(payload.habits[0].id, "habit-00");
    assert.equal(payload.habits[habitCount - 1].id, `habit-${String(habitCount - 1).padStart(2, "0")}`);
  } finally {
    await new Promise((resolve, reject) =>
      server.close((err) => (err ? reject(err) : resolve()))
    );
  }
});
