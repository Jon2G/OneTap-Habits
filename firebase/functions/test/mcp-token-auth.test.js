"use strict";

const { describe, it, before } = require("node:test");
const assert = require("node:assert/strict");
const { createHash, randomBytes } = require("node:crypto");

let hashMcpToken;
let isMcpTokenFormat;
let looksLikeMcpToken;
let generateMcpTokenPlaintext;
let verifyCaller;
let verifyFirebaseCaller;
let MCP_TOKEN_PREFIX;

before(async () => {
  const auth = await import("../lib/auth.js");
  hashMcpToken = auth.hashMcpToken;
  isMcpTokenFormat = auth.isMcpTokenFormat;
  looksLikeMcpToken = auth.looksLikeMcpToken;
  generateMcpTokenPlaintext = auth.generateMcpTokenPlaintext;
  verifyCaller = auth.verifyCaller;
  verifyFirebaseCaller = auth.verifyFirebaseCaller;
  MCP_TOKEN_PREFIX = auth.MCP_TOKEN_PREFIX;
});

function makePlaintext() {
  const payload = randomBytes(32)
    .toString("base64")
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/g, "");
  return `${MCP_TOKEN_PREFIX}${payload}`;
}

const allowOwner = {
  isUidAllowed: (uid) => uid === "uid-owner" || uid === "firebase-uid" || uid === "real-uid",
};

describe("MCP dedicated token helpers", () => {
  it("accepts onetap_mcp_ tokens with >= 256 bits of base64url entropy", () => {
    const ok = makePlaintext();
    assert.equal(looksLikeMcpToken(ok), true);
    assert.equal(isMcpTokenFormat(ok), true);
    assert.equal(hashMcpToken(ok).length, 64);
    assert.equal(generateMcpTokenPlaintext().startsWith(MCP_TOKEN_PREFIX), true);
  });

  it("rejects malformed MCP token shapes", () => {
    assert.equal(isMcpTokenFormat("onetap_mcp_"), false);
    assert.equal(isMcpTokenFormat("onetap_mcp_short"), false);
    assert.equal(isMcpTokenFormat("onetap_mcp_" + "a".repeat(42)), false);
    assert.equal(looksLikeMcpToken("onetap_mcp_nope"), true);
    assert.equal(isMcpTokenFormat("not-a-token"), false);
  });
});

describe("MCP verifyCaller with MCP tokens", () => {
  it("accepts a valid active MCP token and derives UId from the doc", async () => {
    const plaintext = makePlaintext();
    const sha = hashMcpToken(plaintext);
    const docs = new Map([
      [sha, { UId: "uid-owner", label: "Muse", revokedAt: null }],
    ]);

    const result = await verifyCaller(
      { headers: { authorization: `Bearer ${plaintext}` } },
      {
        ...allowOwner,
        getMcpTokenDoc: async (hex) => docs.get(hex) ?? null,
        verifyIdToken: async () => {
          throw new Error("should not verify as ID token");
        },
      }
    );
    assert.deepEqual(result, { uid: "uid-owner" });
  });

  it("rejects revoked MCP tokens", async () => {
    const plaintext = makePlaintext();
    const sha = hashMcpToken(plaintext);
    const result = await verifyCaller(
      { headers: { authorization: `Bearer ${plaintext}` } },
      {
        ...allowOwner,
        getMcpTokenDoc: async (hex) =>
          hex === sha
            ? { UId: "uid-owner", revokedAt: new Date().toISOString() }
            : null,
      }
    );
    assert.equal(result.error, 401);
    assert.match(result.message, /revoked/i);
  });

  it("rejects unknown MCP tokens", async () => {
    const plaintext = makePlaintext();
    const result = await verifyCaller(
      { headers: { authorization: `Bearer ${plaintext}` } },
      { ...allowOwner, getMcpTokenDoc: async () => null }
    );
    assert.equal(result.error, 401);
    assert.match(result.message, /unknown/i);
  });

  it("rejects malformed MCP tokens without touching Firestore", async () => {
    let lookedUp = false;
    const result = await verifyCaller(
      { headers: { authorization: "Bearer onetap_mcp_tooshort" } },
      {
        ...allowOwner,
        getMcpTokenDoc: async () => {
          lookedUp = true;
          return null;
        },
      }
    );
    assert.equal(lookedUp, false);
    assert.equal(result.error, 401);
    assert.match(result.message, /malformed/i);
  });

  it("rejects MCP tokens whose UId is not allowlisted", async () => {
    const plaintext = makePlaintext();
    const sha = hashMcpToken(plaintext);
    const result = await verifyCaller(
      { headers: { authorization: `Bearer ${plaintext}` } },
      {
        isUidAllowed: (uid) => uid === "allowed-only",
        getMcpTokenDoc: async (hex) =>
          hex === sha ? { UId: "other-uid", revokedAt: null } : null,
      }
    );
    assert.equal(result.error, 403);
    assert.match(result.message, /allowlist/i);
  });

  it("still accepts Firebase ID tokens on the allowlist", async () => {
    const result = await verifyCaller(
      { headers: { authorization: "Bearer eyJhbGciOiJSUzI1NiJ9.fake.sig" } },
      {
        ...allowOwner,
        verifyIdToken: async () => ({ uid: "firebase-uid" }),
        getMcpTokenDoc: async () => {
          throw new Error("should not look up MCP token");
        },
      }
    );
    assert.deepEqual(result, { uid: "firebase-uid" });
  });

  it("rejects Firebase ID tokens not on the allowlist", async () => {
    const result = await verifyCaller(
      { headers: { authorization: "Bearer eyJhbGciOiJSUzI1NiJ9.fake.sig" } },
      {
        isUidAllowed: () => false,
        verifyIdToken: async () => ({ uid: "firebase-uid" }),
      }
    );
    assert.equal(result.error, 403);
  });

  it("rejects invalid Firebase ID tokens", async () => {
    const result = await verifyCaller(
      { headers: { authorization: "Bearer not-valid-jwt" } },
      {
        ...allowOwner,
        verifyIdToken: async () => {
          throw new Error("invalid");
        },
      }
    );
    assert.equal(result.error, 401);
    assert.match(result.message, /invalid or expired/i);
  });

  it("never treats tool-body UId as identity (auth header only)", async () => {
    const plaintext = makePlaintext();
    const sha = createHash("sha256").update(plaintext, "utf8").digest("hex");
    const result = await verifyCaller(
      {
        headers: { authorization: `Bearer ${plaintext}` },
        body: { UId: "attacker-uid" },
      },
      {
        ...allowOwner,
        getMcpTokenDoc: async (hex) =>
          hex === sha ? { UId: "real-uid", revokedAt: null } : null,
      }
    );
    assert.deepEqual(result, { uid: "real-uid" });
  });
});

describe("verifyFirebaseCaller (management)", () => {
  it("rejects MCP tokens for management", async () => {
    const plaintext = makePlaintext();
    const result = await verifyFirebaseCaller(
      { headers: { authorization: `Bearer ${plaintext}` } },
      { ...allowOwner }
    );
    assert.equal(result.error, 401);
    assert.match(result.message, /Firebase ID token/i);
  });

  it("accepts Firebase ID tokens on the allowlist", async () => {
    const result = await verifyFirebaseCaller(
      { headers: { authorization: "Bearer eyJ.fake" } },
      {
        ...allowOwner,
        verifyIdToken: async () => ({ uid: "firebase-uid" }),
      }
    );
    assert.deepEqual(result, { uid: "firebase-uid" });
  });
});
