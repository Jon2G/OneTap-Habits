// Pure habit semantics, mirrored from the Android app.
// Mirrors: HabitDailyTargetHelper, HabitScheduleHelper,
// TodayViewModel.StreakLookbackDays (400).
// No Firestore/Admin imports here — unit-testable in isolation.

export interface Habit {
  id: string;
  name: string;
  emoji: string;
  description: string;
  colorHex: string;
  showInWidget: boolean;
  targetDays: number[];
  scheduleMode: number; // 0 = SpecificDays, 1 = TimesPerWeek
  timesPerWeek: number;
  timesPerDay: number;
  sortOrder: number;
  reminderEnabled: boolean;
  reminderTime: string | null;
  createdAt: string;
  isActive: boolean;
}

export const SCHEDULE_SPECIFIC_DAYS = 0;
export const SCHEDULE_TIMES_PER_WEEK = 1;
export const STREAK_LOOKBACK_DAYS = 400;

/** All dates are UTC-midnight "yyyy-MM-dd" strings. */
export const DEFAULT_TIME_ZONE = "America/Mexico_City";

export function clamp(n: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, n));
}

export function dailyTarget(habit: Habit): number {
  return habit.scheduleMode === SCHEDULE_SPECIFIC_DAYS
    ? clamp(habit.timesPerDay, 1, 10)
    : 1;
}

export function isVisibleOnDate(habit: Habit, date: Date): boolean {
  if (habit.scheduleMode === SCHEDULE_TIMES_PER_WEEK) return true;
  // getUTCDay(): Sunday = 0 .. Saturday = 6 — same numbering as .NET DayOfWeek.
  return habit.targetDays.includes(date.getUTCDay());
}

export function sortHabits(habits: Habit[]): Habit[] {
  return [...habits].sort(
    (a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name)
  );
}

export function parseDate(value: string): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!m) return null;
  const d = new Date(Date.UTC(Number(m[1]), Number(m[2]) - 1, Number(m[3])));
  if (
    d.getUTCFullYear() !== Number(m[1]) ||
    d.getUTCMonth() !== Number(m[2]) - 1 ||
    d.getUTCDate() !== Number(m[3])
  ) {
    return null;
  }
  return d;
}

export function formatDate(d: Date): string {
  return d.toISOString().slice(0, 10);
}

export function addDays(d: Date, n: number): Date {
  return new Date(d.getTime() + n * 24 * 60 * 60 * 1000);
}

export function todayInTimeZone(timeZone: string): string {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(new Date());
}

// Consecutive scheduled days meeting the daily target, ending at the most
// recent completed scheduled day on/before endDate. Unscheduled days neither
// count nor break the streak. Window: lookbackDays back from endDate.
export function computeStreak(
  habit: Habit,
  countsByDate: Map<string, number>,
  endDate: string,
  lookbackDays: number = STREAK_LOOKBACK_DAYS
): number {
  const end = parseDate(endDate);
  if (!end) return 0;
  const target = dailyTarget(habit);
  const earliest = addDays(end, -lookbackDays);
  let streak = 0;
  let anchored = false;
  let cursor = end;
  while (cursor.getTime() >= earliest.getTime()) {
    if (isVisibleOnDate(habit, cursor)) {
      const count = countsByDate.get(formatDate(cursor)) ?? 0;
      if (count >= target) {
        anchored = true;
        streak += 1;
      } else if (anchored) {
        break;
      }
    }
    cursor = addDays(cursor, -1);
  }
  return streak;
}
