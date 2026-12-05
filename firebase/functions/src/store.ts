import {
  Firestore,
  CollectionReference,
  QuerySnapshot,
  FieldPath,
} from "firebase-admin/firestore";
import { Habit, sortHabits } from "./semantics";

// Firestore shapes (verified from the app):
//   users/{uid}/habits/{habitId}  — HabitFirestoreDto, snake_case fields.
//   users/{uid}/logs/{yyyy-MM-dd}_{habitId} — LogFirestoreDto:
//     habit_id, date ("yyyy-MM-dd"), is_completed, count.
// A log entry with count 0 does not exist: decrementing to 0 deletes the doc
// (mirrors LogService.DecrementCountAsync -> QueueCloudDelete).

export interface HabitStore {
  listHabits(includeInactive: boolean): Promise<Habit[]>;
  getLogCountsForDate(date: string): Promise<Map<string, number>>;
  getLogCountsInRange(
    startDate: string,
    endDate: string
  ): Promise<Map<string, Map<string, number>>>;
  adjustCount(habitId: string, date: string, delta: 1 | -1): Promise<number>;
}

interface HabitDocData {
  name?: string;
  emoji?: string;
  description?: string;
  color_hex?: string;
  show_in_widget?: boolean;
  target_days?: number[];
  schedule_mode?: number;
  times_per_week?: number;
  times_per_day?: number;
  sort_order?: number;
  reminder_enabled?: boolean;
  reminder_time?: string | null;
  created_at?: string;
  is_active?: boolean;
}

interface LogDocData {
  habit_id?: string;
  date?: string;
  is_completed?: boolean;
  count?: number;
}

function fromHabitDoc(id: string, data: HabitDocData): Habit {
  return {
    id,
    name: data.name ?? "",
    emoji: data.emoji ?? "",
    description: data.description ?? "",
    colorHex: data.color_hex ?? "#4CAF50",
    showInWidget: data.show_in_widget ?? true,
    targetDays: Array.isArray(data.target_days) ? data.target_days : [],
    scheduleMode: typeof data.schedule_mode === "number" ? data.schedule_mode : 0,
    timesPerWeek:
      typeof data.times_per_week === "number" && data.times_per_week >= 1
        ? data.times_per_week
        : 1,
    timesPerDay:
      typeof data.times_per_day === "number" && data.times_per_day >= 1
        ? data.times_per_day
        : 1,
    sortOrder: data.sort_order ?? 0,
    reminderEnabled: data.reminder_enabled ?? false,
    reminderTime: data.reminder_time ?? null,
    createdAt: data.created_at ?? "",
    isActive: data.is_active ?? true,
  };
}

// Mirrors LogFirestoreDto.ResolveCount: count wins, else is_completed means 1.
function resolveCount(data: LogDocData): number {
  if (typeof data.count === "number" && data.count > 0) return data.count;
  return data.is_completed ? 1 : 0;
}

// Mirrors HabitLogDocumentId.ResolveHabitId: habit_id field wins, else the
// doc-id suffix after "yyyy-MM-dd_".
function resolveHabitId(docId: string, dtoHabitId?: string): string {
  if (dtoHabitId && dtoHabitId.trim() !== "") return dtoHabitId;
  if (docId.length > 11 && docId[10] === "_") return docId.slice(11);
  return "";
}

function logDocId(date: string, habitId: string): string {
  return `${date}_${habitId}`;
}

export class FirestoreStore implements HabitStore {
  constructor(
    private readonly db: Firestore,
    private readonly uid: string
  ) {}

  private habitsCol(): CollectionReference {
    return this.db.collection(`users/${this.uid}/habits`);
  }

  private logsCol(): CollectionReference {
    return this.db.collection(`users/${this.uid}/logs`);
  }

  async listHabits(includeInactive: boolean): Promise<Habit[]> {
    const snap = await this.habitsCol().get();
    const habits = snap.docs
      .map((d) => fromHabitDoc(d.id, d.data() as HabitDocData))
      .filter((h) => (includeInactive || h.isActive) && h.name.trim() !== "");
    return sortHabits(habits);
  }

  async getLogCountsForDate(date: string): Promise<Map<string, number>> {
    const snap = await this.logsCol()
      .orderBy(FieldPath.documentId())
      .startAt(`${date}_`)
      .endAt(`${date}_\uF8FF`)
      .get();
    return countsFromSnapshot(snap);
  }

  async getLogCountsInRange(
    startDate: string,
    endDate: string
  ): Promise<Map<string, Map<string, number>>> {
    const snap = await this.logsCol()
      .orderBy(FieldPath.documentId())
      .startAt(`${startDate}_`)
      .endAt(`${endDate}_\uF8FF`)
      .get();
    const byDate = new Map<string, Map<string, number>>();
    for (const doc of snap.docs) {
      const data = doc.data() as LogDocData;
      const count = resolveCount(data);
      if (count <= 0) continue;
      const habitId = resolveHabitId(doc.id, data.habit_id);
      if (!habitId) continue;
      const date = doc.id.slice(0, 10);
      let perDate = byDate.get(date);
      if (!perDate) {
        perDate = new Map<string, number>();
        byDate.set(date, perDate);
      }
      perDate.set(habitId, Math.max(perDate.get(habitId) ?? 0, count));
    }
    return byDate;
  }

  // Transactional read-modify-write: two quick taps (or two clients) cannot
  // lose an increment. Count floors at 0; reaching 0 deletes the log doc.
  async adjustCount(habitId: string, date: string, delta: 1 | -1): Promise<number> {
    const habitRef = this.habitsCol().doc(habitId);
    const logRef = this.logsCol().doc(logDocId(date, habitId));
    return this.db.runTransaction(async (tx) => {
      const habitSnap = await tx.get(habitRef);
      if (!habitSnap.exists) {
        throw new Error(`Unknown habit: ${habitId}`);
      }
      const habit = fromHabitDoc(habitSnap.id, habitSnap.data() as HabitDocData);
      if (!habit.isActive) {
        throw new Error(`Habit is inactive: ${habit.name || habitId}`);
      }
      const logSnap = await tx.get(logRef);
      const current = logSnap.exists
        ? resolveCount(logSnap.data() as LogDocData)
        : 0;
      const next = Math.max(0, current + delta);
      if (next <= 0) {
        tx.delete(logRef);
      } else {
        tx.set(
          logRef,
          {
            habit_id: habitId,
            date,
            is_completed: next > 0,
            count: next,
          },
          { merge: true }
        );
      }
      return next;
    });
  }
}

function countsFromSnapshot(snap: QuerySnapshot): Map<string, number> {
  const counts = new Map<string, number>();
  for (const doc of snap.docs) {
    const data = doc.data() as LogDocData;
    const count = resolveCount(data);
    if (count <= 0) continue;
    const habitId = resolveHabitId(doc.id, data.habit_id);
    if (!habitId) continue;
    counts.set(habitId, Math.max(counts.get(habitId) ?? 0, count));
  }
  return counts;
}
