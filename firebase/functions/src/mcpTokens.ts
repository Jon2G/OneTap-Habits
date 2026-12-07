import { Firestore } from "firebase-admin/firestore";
import { logger } from "firebase-functions";
import { onRequest } from "firebase-functions/v2/https";
import {
  CallerResult,
  generateMcpTokenPlaintext,
  hashMcpToken,
  verifyFirebaseCaller,
} from "./auth";

const MAX_LABEL_LEN = 120;
const DEFAULT_LABEL = "Muse";

type ManageBody = {
  action?: unknown;
  label?: unknown;
  tokenHash?: unknown;
};

export type McpTokensHandlerDeps = {
  verifyFirebaseCaller?: (req: {
    headers: Record<string, string | string[] | undefined>;
  }) => Promise<CallerResult>;
};

function normalizeLabel(raw: unknown): string | { error: string } {
  if (raw == null || raw === "") return DEFAULT_LABEL;
  if (typeof raw !== "string") return { error: "label must be a string" };
  const label = raw.trim();
  if (label.length === 0 || label.length > MAX_LABEL_LEN) {
    return { error: `label must be 1–${MAX_LABEL_LEN} characters` };
  }
  return label;
}

function serializeTimestamp(value: unknown): string | null {
  if (value == null) return null;
  if (typeof value === "string") return value;
  if (
    typeof value === "object" &&
    value !== null &&
    "toDate" in value &&
    typeof (value as { toDate: () => Date }).toDate === "function"
  ) {
    return (value as { toDate: () => Date }).toDate().toISOString();
  }
  return String(value);
}

export function createMcpTokensHandler(
  db: Firestore,
  deps: McpTokensHandlerDeps = {}
) {
  const verify = deps.verifyFirebaseCaller ?? verifyFirebaseCaller;
  return async (
    req: {
      method?: string;
      body?: unknown;
      headers: Record<string, string | string[] | undefined>;
    },
    res: {
      status: (code: number) => { json: (body: unknown) => void };
    }
  ): Promise<void> => {
    if (req.method === "GET") {
      res.status(200).json({ status: "ok", service: "onetap-habits-mcp-tokens" });
      return;
    }
    if (req.method !== "POST") {
      res.status(405).json({ error: "Method not allowed" });
      return;
    }

    const caller = await verify(req);
    if ("error" in caller) {
      logger.warn("mcpTokens.auth_rejected", { status: caller.error });
      res.status(caller.error).json({ error: caller.message });
      return;
    }

    const body = (req.body ?? {}) as ManageBody;
    const action = typeof body.action === "string" ? body.action : "";

    try {
      if (action === "create") {
        const labelOrErr = normalizeLabel(body.label);
        if (typeof labelOrErr === "object") {
          res.status(400).json({ error: labelOrErr.error });
          return;
        }
        const plaintext = generateMcpTokenPlaintext();
        const tokenHash = hashMcpToken(plaintext);
        const createdAt = new Date().toISOString();
        await db.collection("McpTokens").doc(tokenHash).set({
          UId: caller.uid,
          label: labelOrErr,
          createdAt,
          revokedAt: null,
        });
        logger.info("mcpTokens.created", {
          uidHash: hashMcpToken(caller.uid).slice(0, 8),
          tokenHashPrefix: tokenHash.slice(0, 8),
          label: labelOrErr,
        });
        // Plaintext returned once; never logged.
        res.status(200).json({
          token: plaintext,
          tokenHash,
          label: labelOrErr,
          createdAt,
        });
        return;
      }

      if (action === "list") {
        const snap = await db
          .collection("McpTokens")
          .where("UId", "==", caller.uid)
          .get();
        const tokens = snap.docs
          .map((doc) => {
            const data = doc.data();
            return {
              tokenHash: doc.id,
              tokenHashPrefix: doc.id.slice(0, 8),
              label: typeof data.label === "string" ? data.label : "",
              createdAt: serializeTimestamp(data.createdAt),
              revokedAt: serializeTimestamp(data.revokedAt),
              active: data.revokedAt == null || data.revokedAt === "",
            };
          })
          .sort((a, b) => String(b.createdAt).localeCompare(String(a.createdAt)));
        res.status(200).json({ tokens });
        return;
      }

      if (action === "revoke") {
        const tokenHash =
          typeof body.tokenHash === "string" ? body.tokenHash.trim() : "";
        if (!/^[a-f0-9]{64}$/i.test(tokenHash)) {
          res.status(400).json({ error: "tokenHash must be a 64-char hex SHA-256" });
          return;
        }
        const ref = db.collection("McpTokens").doc(tokenHash.toLowerCase());
        const snap = await ref.get();
        if (!snap.exists) {
          res.status(404).json({ error: "Token not found" });
          return;
        }
        const data = snap.data()!;
        if (data.UId !== caller.uid) {
          res.status(403).json({ error: "Token is not owned by this user" });
          return;
        }
        if (data.revokedAt != null && data.revokedAt !== "") {
          res.status(200).json({
            tokenHash: snap.id,
            revokedAt: serializeTimestamp(data.revokedAt),
            alreadyRevoked: true,
          });
          return;
        }
        const revokedAt = new Date().toISOString();
        await ref.update({ revokedAt });
        logger.info("mcpTokens.revoked", {
          uidHash: hashMcpToken(caller.uid).slice(0, 8),
          tokenHashPrefix: snap.id.slice(0, 8),
        });
        res.status(200).json({
          tokenHash: snap.id,
          revokedAt,
          alreadyRevoked: false,
        });
        return;
      }

      res.status(400).json({
        error: 'Unknown action. Use "create", "list", or "revoke".',
      });
    } catch (error) {
      logger.error("mcpTokens.error", {
        detail: error instanceof Error ? error.message : String(error),
      });
      res.status(500).json({
        error: "Internal error",
        detail: error instanceof Error ? error.message : String(error),
      });
    }
  };
}

export function registerMcpTokensFunction(db: Firestore) {
  return onRequest(createMcpTokensHandler(db));
}
