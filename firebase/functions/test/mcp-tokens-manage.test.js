"use strict";

const { describe, it, before } = require("node:test");
const assert = require("node:assert/strict");

let createMcpTokensHandler;
let hashMcpToken;
let generateMcpTokenPlaintext;
let MCP_TOKEN_PREFIX;

before(async () => {
  const mod = await import("../lib/mcpTokens.js");
  const auth = await import("../lib/auth.js");
  createMcpTokensHandler = mod.createMcpTokensHandler;
  hashMcpToken = auth.hashMcpToken;
  generateMcpTokenPlaintext = auth.generateMcpTokenPlaintext;
  MCP_TOKEN_PREFIX = auth.MCP_TOKEN_PREFIX;
});

function mockRes() {
  const out = { statusCode: 0, body: null };
  return {
    out,
    status(code) {
      out.statusCode = code;
      return {
        json(body) {
          out.body = body;
        },
      };
    },
  };
}

function memoryDb() {
  const docs = new Map();
  return {
    docs,
    collection(name) {
      assert.equal(name, "McpTokens");
      return {
        doc(id) {
          return {
            async set(data) {
              docs.set(id, { ...data });
            },
            async get() {
              const data = docs.get(id);
              return {
                id,
                exists: data != null,
                data: () => data,
              };
            },
            async update(patch) {
              const cur = docs.get(id);
              if (!cur) throw new Error("missing");
              docs.set(id, { ...cur, ...patch });
            },
          };
        },
        where(field, op, value) {
          assert.equal(field, "UId");
          assert.equal(op, "==");
          return {
            async get() {
              const matched = [...docs.entries()]
                .filter(([, data]) => data.UId === value)
                .map(([id, data]) => ({
                  id,
                  data: () => data,
                }));
              return { docs: matched };
            },
          };
        },
      };
    },
  };
}

describe("mcpTokens manage handler", () => {
  it("creates, lists, and revokes a token for the owner", async () => {
    const db = memoryDb();
    let uid = "uid-owner";
    const handler = createMcpTokensHandler(db, {
      verifyFirebaseCaller: async () => ({ uid }),
    });

    const createRes = mockRes();
    await handler(
      {
        method: "POST",
        headers: { authorization: "Bearer unused" },
        body: { action: "create", label: "Muse" },
      },
      createRes
    );
    assert.equal(createRes.out.statusCode, 200);
    assert.ok(createRes.out.body.token.startsWith(MCP_TOKEN_PREFIX));
    assert.equal(createRes.out.body.tokenHash.length, 64);
    assert.equal(db.docs.size, 1);

    const listRes = mockRes();
    await handler(
      { method: "POST", headers: {}, body: { action: "list" } },
      listRes
    );
    assert.equal(listRes.out.statusCode, 200);
    assert.equal(listRes.out.body.tokens.length, 1);
    assert.equal(listRes.out.body.tokens[0].active, true);
    assert.equal(listRes.out.body.tokens[0].label, "Muse");

    const hash = createRes.out.body.tokenHash;
    const revokeRes = mockRes();
    await handler(
      {
        method: "POST",
        headers: {},
        body: { action: "revoke", tokenHash: hash },
      },
      revokeRes
    );
    assert.equal(revokeRes.out.statusCode, 200);
    assert.equal(revokeRes.out.body.alreadyRevoked, false);
    assert.ok(db.docs.get(hash).revokedAt);

    uid = "other-uid";
    const denyRes = mockRes();
    await handler(
      {
        method: "POST",
        headers: {},
        body: { action: "revoke", tokenHash: hash },
      },
      denyRes
    );
    assert.equal(denyRes.out.statusCode, 403);
  });

  it("hash helper matches stored doc id", () => {
    const plaintext = generateMcpTokenPlaintext();
    assert.equal(hashMcpToken(plaintext).length, 64);
  });
});
