const test = require("node:test");
const assert = require("node:assert/strict");
const {
  dailyTarget,
  isVisibleOnDate,
  computeStreak,
  parseDate,
  sortHabits,
} = require("../lib/semantics.js");

const specific = (over = {}) => ({
  id: "h1",
  name: "Run",
  emoji: "",
  description: "",
  colorHex: "#4CAF50",
  showInWidget: true,
  targetDays: [1, 3, 5],
  scheduleMode: 0,
  timesPerWeek: 1,
  timesPerDay: 2,
  sortOrder: 0,
  reminderEnabled: false,
  reminderTime: null,
  createdAt: "",
  isActive: true,
  ...over,
});
const weekly = (over = {}) =>
  specific({ scheduleMode: 1, targetDays: [], timesPerDay: 1, ...over });

test("dailyTarget clamps TimesPerDay 1..10 for SpecificDays, else 1", () => {
  assert.equal(dailyTarget(specific({ timesPerDay: 2 })), 2);
  assert.equal(dailyTarget(specific({ timesPerDay: 0 })), 1);
  assert.equal(dailyTarget(specific({ timesPerDay: 99 })), 10);
  assert.equal(dailyTarget(weekly({ timesPerDay: 5 })), 1);
});

test("isVisibleOnDate: TimesPerWeek always visible; SpecificDays only on target days", () => {
  // 2026-11-23 is a Monday, 2026-11-24 a Tuesday.
  assert.equal(isVisibleOnDate(specific(), parseDate("2026-11-23")), true);
  assert.equal(isVisibleOnDate(specific(), parseDate("2026-11-24")), false);
  assert.equal(isVisibleOnDate(weekly(), parseDate("2026-11-24")), true);
});

test("computeStreak counts consecutive scheduled days meeting target", () => {
  const habit = specific({
    targetDays: [0, 1, 2, 3, 4, 5, 6],
    timesPerDay: 1,
  });
  const counts = new Map([
    ["2026-11-20", 1],
    ["2026-11-21", 1],
    ["2026-11-22", 1],
  ]);
  assert.equal(computeStreak(habit, counts, "2026-11-22"), 3);
});

test("computeStreak anchors at the most recent completed scheduled day", () => {
  const habit = specific({
    targetDays: [0, 1, 2, 3, 4, 5, 6],
    timesPerDay: 1,
  });
  const counts = new Map([
    ["2026-11-20", 1],
    ["2026-11-21", 1],
  ]);
  // 2026-11-22 (Sun) not done yet; streak still 2.
  assert.equal(computeStreak(habit, counts, "2026-11-22"), 2);
});

test("computeStreak skips unscheduled days without breaking", () => {
  const habit = specific({ targetDays: [1, 3, 5], timesPerDay: 1 });
  // Fri 2026-11-20, Mon 2026-11-23, Wed 2026-11-25 — all scheduled.
  const counts = new Map([
    ["2026-11-20", 1],
    ["2026-11-23", 1],
    ["2026-11-25", 1],
  ]);
  assert.equal(computeStreak(habit, counts, "2026-11-25"), 3);
});

test("computeStreak breaks on a missed scheduled day", () => {
  const habit = specific({
    targetDays: [0, 1, 2, 3, 4, 5, 6],
    timesPerDay: 1,
  });
  const counts = new Map([
    ["2026-11-20", 1],
    ["2026-11-22", 1],
  ]);
  // 2026-11-21 (Sat) scheduled but missed.
  assert.equal(computeStreak(habit, counts, "2026-11-22"), 1);
});

test("computeStreak requires meeting the daily target", () => {
  const habit = specific({
    targetDays: [0, 1, 2, 3, 4, 5, 6],
    timesPerDay: 2,
  });
  const counts = new Map([
    ["2026-11-21", 1],
    ["2026-11-22", 2],
  ]);
  assert.equal(computeStreak(habit, counts, "2026-11-22"), 1);
});

test("computeStreak is 0 with no completed scheduled day", () => {
  const habit = specific({
    targetDays: [0, 1, 2, 3, 4, 5, 6],
    timesPerDay: 1,
  });
  assert.equal(computeStreak(habit, new Map(), "2026-11-22"), 0);
});

test("sortHabits orders by sortOrder then name", () => {
  const habits = [
    specific({ id: "b", name: "Beta", sortOrder: 1 }),
    specific({ id: "a", name: "Alpha", sortOrder: 0 }),
    specific({ id: "c", name: "Gamma", sortOrder: 1 }),
  ];
  assert.deepEqual(
    sortHabits(habits).map((h) => h.id),
    ["a", "b", "c"]
  );
});
