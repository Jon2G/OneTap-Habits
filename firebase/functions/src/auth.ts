import { getAuth, DecodedIdToken } from "firebase-admin/auth";
import { defineString } from "firebase-functions/params";

// Comma-separated Firebase Auth UIDs allowed to call the MCP function.
// Set in firebase/functions/.env (gitignored) or via the MCP_ALLOWED_UIDS
// GitHub secret (the deploy workflow writes it to .env before deploying).
// Find a UID in Firebase console -> Authentication -> Users.
// Empty = deny everyone (fail closed).
export const allowedUidsParam = defineString("ALLOWED_UIDS", { default: "" });

export type CallerResult = { uid: string } | { error: number; message: string };

export async function verifyCaller(req: {
  headers: Record<string, string | string[] | undefined>;
}): Promise<CallerResult> {
  const raw = req.headers.authorization;
  const header = Array.isArray(raw) ? raw[0] : raw ?? "";
  const match = /^Bearer\s+(.+)$/.exec(header.trim());
  if (!match) {
    return {
      error: 401,
      message: "Missing Authorization: Bearer <Firebase ID token>",
    };
  }
  let decoded: DecodedIdToken;
  try {
    decoded = await getAuth().verifyIdToken(match[1]);
  } catch {
    return { error: 401, message: "Invalid or expired Firebase ID token" };
  }
  const allowed = allowedUidsParam
    .value()
    .split(",")
    .map((s) => s.trim())
    .filter((s) => s !== "");
  if (!allowed.includes(decoded.uid)) {
    return { error: 403, message: "UID is not on the MCP allowlist" };
  }
  return { uid: decoded.uid };
}
