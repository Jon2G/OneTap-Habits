import { Server } from "@modelcontextprotocol/sdk/server/index.js";
import {
  CallToolRequestSchema,
  ListToolsRequestSchema,
  McpError,
  ErrorCode,
} from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import {
  Habit,
  dailyTarget,
  isVisibleOnDate,
  computeStreak,
  parseDate,
  formatDate,
  addDays,
  todayInTimeZone,
  DEFAULT_TIME_ZONE,
  STREAK_LOOKBACK_DAYS,
} from "./semantics";
import { HabitStore } from "./store";

// NOTE: this file intentionally uses the low-level `Server` API instead of
// `McpServer.tool()`: the high-level helper's generic inference over the zod
// schemas trips TS2589 ("type instantiation is excessively deep") with the
// installed SDK/zod versions. Hand-written JSON schemas + `z.object().parse()`
// give the same tools/list + tools/call behavior with plain, checkable types.

const dateJsonSchema = {
  type: "string",
  pattern: "^\\d{4}-\\d{2}-\\d{2}$",
  description: "Date as yyyy-MM-dd; default is today (America/Mexico_City).",
};

const TOOL_DEFS: Array<{
  name: string;
  description: string;
  inputSchema: {
    type: "object";
    properties: Record<string, unknown>;
    required?: string[];
  };
}> = [
  {
    name: "list_habits",
    description: "List habits (active by default).",
    inputSchema: {
      type: "object",
      properties: {
        include_inactive: {
          type: "boolean",
          description: "Include inactive habits.",
        },
      },
    },
  },
  {
    name: "get_today",
    description:
      "Habits scheduled for a date (default today, America/Mexico_City) with count, daily target and completed flag.",
    inputSchema: { type: "object", properties: { date: dateJsonSchema } },
  },
  {
    name: "log_completion",
    description: "Add 1 to a habit's count for a date (default today).",
    inputSchema: {
      type: "object",
      properties: {
        habit: {
          type: "string",
          description: "Habit id or exact name (case-insensitive).",
        },
        date: dateJsonSchema,
      },
      required: ["habit"],
    },
  },
  {
    name: "decrement_count",
    description:
      "Subtract 1 from a habit's count for a date (floored at 0; a count of 0 removes the log entry).",
    inputSchema: {
      type: "object",
      properties: {
        habit: {
          type: "string",
          description: "Habit id or exact name (case-insensitive).",
        },
        date: dateJsonSchema,
      },
      required: ["habit"],
    },
  },
  {
    name: "get_streak",
    description:
      "Consecutive scheduled days meeting the daily target, ending at the most recent completed scheduled day on/before the date.",
    inputSchema: {
      type: "object",
      properties: {
        habit: {
          type: "string",
          description: "Habit id or exact name (case-insensitive).",
        },
        date: dateJsonSchema,
      },
      required: ["habit"],
    },
  },
];

const dateArg = z
  .string()
  .regex(/^\d{4}-\d{2}-\d{2}$/, "date must be yyyy-MM-dd")
  .optional();

const listHabitsArgs = z.object({ include_inactive: z.boolean().optional() });
const getTodayArgs = z.object({ date: dateArg });
const habitDateArgs = z.object({ habit: z.string(), date: dateArg });

function resolveDate(input: string | undefined): string {
  if (input) {
    if (!parseDate(input)) throw new Error(`Invalid date: ${input}`);
    return input;
  }
  return todayInTimeZone(DEFAULT_TIME_ZONE);
}

function toDate(value: string): Date {
  const d = parseDate(value);
  if (!d) throw new Error(`Invalid date: ${value}`);
  return d;
}

async function resolveHabit(store: HabitStore, ref: string): Promise<Habit> {
  const habits = await store.listHabits(false);
  const exact = habits.find((h) => h.id === ref);
  if (exact) return exact;
  const byName = habits.filter(
    (h) => h.name.toLowerCase() === ref.toLowerCase()
  );
  if (byName.length === 1) return byName[0];
  if (byName.length > 1) throw new Error(`Ambiguous habit name: ${ref}`);
  throw new Error(`Unknown habit: ${ref}`);
}

function habitSummary(h: Habit) {
  return {
    id: h.id,
    name: h.name,
    emoji: h.emoji,
    description: h.description,
    colorHex: h.colorHex,
    showInWidget: h.showInWidget,
    targetDays: h.targetDays,
    scheduleMode: h.scheduleMode,
    timesPerWeek: h.timesPerWeek,
    timesPerDay: h.timesPerDay,
    dailyTarget: dailyTarget(h),
    sortOrder: h.sortOrder,
    isActive: h.isActive,
  };
}

function textResult(value: unknown) {
  return {
    content: [{ type: "text" as const, text: JSON.stringify(value, null, 2) }],
  };
}

function toolError(message: string) {
  return {
    content: [{ type: "text" as const, text: `Error: ${message}` }],
    isError: true,
  };
}

export function createMcpServer(store: HabitStore): Server {
  const server = new Server(
    { name: "onetap-habits", version: "1.0.0" },
    { capabilities: { tools: {} } }
  );

  server.setRequestHandler(ListToolsRequestSchema, async () => ({
    tools: TOOL_DEFS,
  }));

  server.setRequestHandler(CallToolRequestSchema, async (request) => {
    const { name, arguments: args } = request.params;
    try {
      switch (name) {
        case "list_habits": {
          const a = listHabitsArgs.parse(args ?? {});
          const habits = await store.listHabits(a.include_inactive ?? false);
          return textResult({ habits: habits.map(habitSummary) });
        }
        case "get_today": {
          const a = getTodayArgs.parse(args ?? {});
          const day = resolveDate(a.date);
          const habits = await store.listHabits(false);
          const counts = await store.getLogCountsForDate(day);
          const target = toDate(day);
          const items = habits
            .filter((h) => isVisibleOnDate(h, target))
            .map((h) => {
              const count = counts.get(h.id) ?? 0;
              const need = dailyTarget(h);
              return {
                ...habitSummary(h),
                date: day,
                count,
                dailyTarget: need,
                completed: count >= need,
              };
            });
          return textResult({ date: day, habits: items });
        }
        case "log_completion": {
          const a = habitDateArgs.parse(args ?? {});
          const day = resolveDate(a.date);
          const h = await resolveHabit(store, a.habit);
          const count = await store.adjustCount(h.id, day, 1);
          return textResult({
            habit: h.name,
            habitId: h.id,
            date: day,
            count,
            dailyTarget: dailyTarget(h),
            completed: count >= dailyTarget(h),
          });
        }
        case "decrement_count": {
          const a = habitDateArgs.parse(args ?? {});
          const day = resolveDate(a.date);
          const h = await resolveHabit(store, a.habit);
          const count = await store.adjustCount(h.id, day, -1);
          return textResult({
            habit: h.name,
            habitId: h.id,
            date: day,
            count,
            dailyTarget: dailyTarget(h),
            completed: count >= dailyTarget(h),
          });
        }
        case "get_streak": {
          const a = habitDateArgs.parse(args ?? {});
          const day = resolveDate(a.date);
          const h = await resolveHabit(store, a.habit);
          const end = toDate(day);
          const start = formatDate(addDays(end, -STREAK_LOOKBACK_DAYS));
          const byDate = await store.getLogCountsInRange(start, day);
          const counts = new Map<string, number>();
          for (const [d, perHabit] of byDate) {
            const c = perHabit.get(h.id);
            if (typeof c === "number") counts.set(d, c);
          }
          const streak = computeStreak(h, counts, day);
          return textResult({
            habit: h.name,
            habitId: h.id,
            date: day,
            streak,
            dailyTarget: dailyTarget(h),
          });
        }
        default:
          throw new McpError(
            ErrorCode.MethodNotFound,
            `Unknown tool: ${name}`
          );
      }
    } catch (err) {
      if (err instanceof McpError) throw err;
      return toolError(err instanceof Error ? err.message : String(err));
    }
  });

  return server;
}
