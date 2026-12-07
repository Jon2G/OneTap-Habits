import { createHash, randomBytes } from "node:crypto";
import { getAuth, DecodedIdToken } from "firebase-admin/auth";
import { getFirestore } from "firebase-admin/firestore";
import { defineString } from "firebase-functions/params";

// Comma-separated Firebase Auth UIDs allowed to call the MCP function.
// Set in firebase/functions/.env (gitignored) or via the MCP_ALLOWED_UIDS
// GitHub secret (the deploy workflow writes it to .env before deploying).
// Find a UID in Firebase console -> Authentication -> Users.
// Empty = deny everyone (fail closed).
export const allowedUidsParam = defineString("ALLOWED_UIDS", { default: "" });

export type CallerResult = { uid: string } | { error: number; message: string };

export interface McpTokenDoc {
  UId: string;
  label?: string;
  createdAt?: unknown;
  revokedAt?: unknown | null;
}

export interface AuthDeps {
  verifyIdToken?: (token: string) => Promise<{ uid: string }>;
  getMcpTokenDoc?: (sha256Hex: string) => Promise<McpTokenDoc | null>;
  /** Override allowlist for tests. Default reads ALLOWED_UIDS param. */
  isUidAllowed?: (uid: string) => boolean;
}

/** Prefix for dedicated MCP API tokens (not Firebase ID tokens). */
export const MCP_TOKEN_PREFIX = "onetap_mcp_";

/**
 * onetap_mcp_ + base64url of >= 32 bytes (256 bits).
 * 32 bytes → 43 base64url chars without padding.
 */
const MCP_TOKEN_RE = /^onetap_mcp_[A-Za-z0-9_-]{43,}$/;

export function isMcpTokenFormat(token: string): boolean {
  return MCP_TOKEN_RE.test(token);
}

export function looksLikeMcpToken(token: string): boolean {
  return token.startsWith(MCP_TOKEN_PREFIX);
}

/** SHA-256 hex of the full plaintext token (including prefix). Never log plaintext. */
export function hashMcpToken(plaintext: string): string {
  return createHash("sha256").update(plaintext, "utf8").digest("hex");
}

/** Generate a new plaintext MCP token (show once; store only the hash). */
export function generateMcpTokenPlaintext(): string {
  const payload = randomBytes(32)
    .toString("base64")
    .replace(/\+/g, "-")
    .replace(/\//g, "_")
    .replace(/=+$/g, "");
  return `${MCP_TOKEN_PREFIX}${payload}`;
}

export function parseAllowedUids(raw: string): string[] {
  return raw
    .split(",")
    .map((s) => s.trim())
    .filter((s) => s !== "");
}

export function defaultIsUidAllowed(uid: string): boolean {
  return parseAllowedUids(allowedUidsParam.value()).includes(uid);
}

function defaultVerifyIdToken(token: string): Promise<DecodedIdToken> {
  return getAuth().verifyIdToken(token);
}

async function defaultGetMcpTokenDoc(
  sha256Hex: string
): Promise<McpTokenDoc | null> {
  const snap = await getFirestore().collection("McpTokens").doc(sha256Hex).get();
  if (!snap.exists) {
    return null;
  }
  return snap.data() as McpTokenDoc;
}

function isRevoked(doc: McpTokenDoc): boolean {
  return doc.revokedAt != null && doc.revokedAt !== "";
}

/**
 * Verify Authorization Bearer (Firebase ID token or onetap_mcp_…).
 * UId only from credential; never from tool args; never log plaintext.
 * Both paths require the UID to be on ALLOWED_UIDS (fail closed).
 */
export async function verifyCaller(
  req: {
    headers: Record<string, string | string[] | undefined>;
  },
  deps: AuthDeps = {}
): Promise<CallerResult> {
  const raw = req.headers.authorization;
  const header = Array.isArray(raw) ? raw[0] : raw ?? "";
  const match = /^Bearer\s+(.+)$/.exec(header.trim());
  if (!match) {
    return {
      error: 401,
      message:
        "Missing Authorization: Bearer <Firebase ID token or onetap_mcp_… token>",
    };
  }

  const bearer = match[1].trim();
  if (!bearer) {
    return { error: 401, message: "Malformed Authorization Bearer token" };
  }

  const isUidAllowed = deps.isUidAllowed ?? defaultIsUidAllowed;

  if (looksLikeMcpToken(bearer)) {
    if (!isMcpTokenFormat(bearer)) {
      return { error: 401, message: "Malformed MCP token" };
    }
    const sha = hashMcpToken(bearer);
    const getDoc = deps.getMcpTokenDoc ?? defaultGetMcpTokenDoc;
    const doc = await getDoc(sha);
    if (!doc) {
      return { error: 401, message: "Unknown MCP token" };
    }
    if (isRevoked(doc)) {
      return { error: 401, message: "Revoked MCP token" };
    }
    if (!doc.UId || typeof doc.UId !== "string") {
      return { error: 401, message: "Invalid MCP token metadata" };
    }
    if (!isUidAllowed(doc.UId)) {
      return { error: 403, message: "UID is not on the MCP allowlist" };
    }
    return { uid: doc.UId };
  }

  let decoded: { uid: string };
  try {
    const verify = deps.verifyIdToken ?? defaultVerifyIdToken;
    decoded = await verify(bearer);
  } catch {
    return { error: 401, message: "Invalid or expired Firebase ID token" };
  }
  if (!isUidAllowed(decoded.uid)) {
    return { error: 403, message: "UID is not on the MCP allowlist" };
  }
  return { uid: decoded.uid };
}

/**
 * Firebase ID-token auth only (for management endpoints).
 * Rejects MCP bearer tokens so create/list/revoke stay owner-gated by a live session.
 */
export async function verifyFirebaseCaller(
  req: {
    headers: Record<string, string | string[] | undefined>;
  },
  deps: AuthDeps = {}
): Promise<CallerResult> {
  const raw = req.headers.authorization;
  const header = Array.isArray(raw) ? raw[0] : raw ?? "";
  const match = /^Bearer\s+(.+)$/.exec(header.trim());
  if (!match) {
    return {
      error: 401,
      message: "Missing Authorization: Bearer <Firebase ID token>",
    };
  }
  const bearer = match[1].trim();
  if (!bearer) {
    return { error: 401, message: "Malformed Authorization Bearer token" };
  }
  if (looksLikeMcpToken(bearer)) {
    return {
      error: 401,
      message: "Management requires a Firebase ID token, not an MCP token",
    };
  }

  let decoded: { uid: string };
  try {
    const verify = deps.verifyIdToken ?? defaultVerifyIdToken;
    decoded = await verify(bearer);
  } catch {
    return { error: 401, message: "Invalid or expired Firebase ID token" };
  }

  const isUidAllowed = deps.isUidAllowed ?? defaultIsUidAllowed;
  if (!isUidAllowed(decoded.uid)) {
    return { error: 403, message: "UID is not on the MCP allowlist" };
  }
  return { uid: decoded.uid };
}
