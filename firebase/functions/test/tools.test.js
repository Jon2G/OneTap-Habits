const test = require("node:test");
const assert = require("node:assert/strict");
const { Client } = require("@modelcontextprotocol/sdk/client/index.js");
const { InMemoryTransport } = require("@modelcontextprotocol/sdk/inMemory.js");
const { createMcpServer } = require("../lib/server.js");

// In-memory stand-in for FirestoreStore: same interface, no Firebase.
class FakeStore {
  constructor() {
    this.habits = [
      {
        id: "h-run",
        name: "Run",
        emoji: "🏃",
        description: "",
        colorHex: "#4CAF50",
        showInWidget: true,
        targetDays: [0, 1, 2, 3, 4, 5, 6],
        scheduleMode: 0,
        timesPerWeek: 1,
        timesPerDay: 1,
        sortOrder: 0,
        reminderEnabled: false,
        reminderTime: null,
        createdAt: "",
        isActive: true,
      },
      {
        id: "h-read",
        name: "Read",
        emoji: "📚",
        description: "",
        colorHex: "#2196F3",
        showInWidget: true,
        targetDays: [1, 3, 5],
        scheduleMode: 0,
        timesPerWeek: 1,
        timesPerDay: 2,
        sortOrder: 1,
        reminderEnabled: false,
        reminderTime: null,
        createdAt: "",
        isActive: true,
      },
    ];
    this.counts = new Map(); // `${date}|${habitId}` -> count
  }

  async listHabits(includeInactive) {
    return this.habits.filter((h) => includeInactive || h.isActive);
  }

  async getLogCountsForDate(date) {
    const out = new Map();
    for (const [key, value] of this.counts) {
      const [d, habitId] = key.split("|");
      if (d === date && value > 0) out.set(habitId, value);
    }
    return out;
  }

  async getLogCountsInRange(start, end) {
    const out = new Map();
    for (const [key, value] of this.counts) {
      const [d, habitId] = key.split("|");
      if (d >= start && d <= end && value > 0) {
        if (!out.has(d)) out.set(d, new Map());
        out.get(d).set(habitId, value);
      }
    }
    return out;
  }

  async adjustCount(habitId, date, delta) {
    const habit = this.habits.find((h) => h.id === habitId);
    if (!habit) throw new Error(`Unknown habit: ${habitId}`);
    const key = `${date}|${habitId}`;
    const next = Math.max(0, (this.counts.get(key) ?? 0) + delta);
    if (next <= 0) this.counts.delete(key);
    else this.counts.set(key, next);
    return next;
  }
}

async function connectClient(store) {
  const [clientTransport, serverTransport] =
    InMemoryTransport.createLinkedPair();
  const client = new Client(
    { name: "test-client", version: "1.0.0" },
    { capabilities: {} }
  );
  const server = createMcpServer(store);
  await server.connect(serverTransport);
  await client.connect(clientTransport);
  return client;
}

async function call(client, name, args) {
  const res = await client.callTool({ name, arguments: args });
  assert.equal(res.isError, undefined, `tool ${name} errored: ${JSON.stringify(res.content)}`);
  return JSON.parse(res.content[0].text);
}

test("list_habits returns habits sorted by sortOrder", async () => {
  const client = await connectClient(new FakeStore());
  const res = await call(client, "list_habits", {});
  assert.deepEqual(
    res.habits.map((h) => h.id),
    ["h-run", "h-read"]
  );
});

test("get_today shows counts, targets and completed flags", async () => {
  const store = new FakeStore();
  store.counts.set("2026-11-23|h-run", 1);
  store.counts.set("2026-11-23|h-read", 1);
  const client = await connectClient(store);
  // 2026-11-23 is a Monday: both habits are scheduled.
  const res = await call(client, "get_today", { date: "2026-11-23" });
  assert.equal(res.date, "2026-11-23");
  assert.equal(res.habits.length, 2);
  const run = res.habits.find((h) => h.id === "h-run");
  const read = res.habits.find((h) => h.id === "h-read");
  assert.equal(run.count, 1);
  assert.equal(run.completed, true);
  assert.equal(read.count, 1);
  assert.equal(read.dailyTarget, 2);
  assert.equal(read.completed, false);
});

test("get_today hides SpecificDays habits on unscheduled days", async () => {
  const client = await connectClient(new FakeStore());
  // 2026-11-24 is a Tuesday: Read (Mon/Wed/Fri) is not scheduled.
  const res = await call(client, "get_today", { date: "2026-11-24" });
  assert.deepEqual(
    res.habits.map((h) => h.id),
    ["h-run"]
  );
});

test("log_completion increments and decrement floors at 0", async () => {
  const client = await connectClient(new FakeStore());
  let res = await call(client, "log_completion", {
    habit: "Run",
    date: "2026-11-23",
  });
  assert.equal(res.count, 1);
  res = await call(client, "log_completion", {
    habit: "Run",
    date: "2026-11-23",
  });
  assert.equal(res.count, 2);
  res = await call(client, "decrement_count", {
    habit: "Run",
    date: "2026-11-23",
  });
  assert.equal(res.count, 1);
  res = await call(client, "decrement_count", {
    habit: "Run",
    date: "2026-11-23",
  });
  assert.equal(res.count, 0);
  res = await call(client, "decrement_count", {
    habit: "Run",
    date: "2026-11-23",
  });
  assert.equal(res.count, 0);
});

test("habits resolve by id or case-insensitive name", async () => {
  const client = await connectClient(new FakeStore());
  const byId = await call(client, "log_completion", {
    habit: "h-read",
    date: "2026-11-23",
  });
  assert.equal(byId.habitId, "h-read");
  const byName = await call(client, "log_completion", {
    habit: "read",
    date: "2026-11-23",
  });
  assert.equal(byName.count, 2);
});

test("unknown habit returns a tool error", async () => {
  const client = await connectClient(new FakeStore());
  const res = await client.callTool({
    name: "log_completion",
    arguments: { habit: "Nope", date: "2026-11-23" },
  });
  assert.equal(res.isError, true);
});

test("get_streak counts consecutive scheduled days", async () => {
  const store = new FakeStore();
  store.counts.set("2026-11-20|h-run", 1);
  store.counts.set("2026-11-21|h-run", 1);
  store.counts.set("2026-11-22|h-run", 1);
  const client = await connectClient(store);
  const res = await call(client, "get_streak", {
    habit: "Run",
    date: "2026-11-22",
  });
  assert.equal(res.streak, 3);
});
