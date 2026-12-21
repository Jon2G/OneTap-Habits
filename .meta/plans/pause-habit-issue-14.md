# Plan: Pause a habit (issue #14)

## Goal

A first-class paused state for a habit: temporary, reversible, with an
optional resume date. While paused the habit is not pending anywhere
(Today, reminders, widget, MCP `get_today`), history is preserved, and
paused days do not break streaks or weekly progress.

## Current state (verified on `main`, Dec 20, 2026)

- `src/OneTapHabits.Core/Models/Habit.cs` — no pause fields. `IsActive`
  exists and behaves as an active/archived flag; do not overload it.
- `src/Services/Firestore/HabitFirestoreDto.cs` — maps `is_active`;
  new fields follow the same pattern (`paused_at`, `resume_on`).
- `src/OneTapHabits.Core/Services/HabitScheduleHelper.cs` —
  `IsVisibleOnDate` / `IsScheduledForCalendarLine` decide visibility;
  pause must compose with schedule, not replace it.
- `firebase/functions/src/semantics.ts` — MCP mirror of the app
  semantics (`isVisibleOnDate`, `computeStreak`, `Habit` interface).
  Any pause rule added in C# must be mirrored here, with tests in
  `firebase/functions/test/semantics.test.js`.
- Streak/weekly progress: `StreakService`, `WeeklyProgressService`
  (Core) already skip unscheduled days; paused days get the same
  treatment.
- Reminders: `HabitReminderScheduleHelper` (Core) +
  `AndroidHabitReminderService` must not schedule paused habits.
- Widget: `WidgetSnapshot` / `HabitsWidgetProvider` exclude paused.

## Design decisions to confirm before coding

1. Fields: `PausedAt` (DateTimeOffset?, null = not paused) and
   `ResumeOn` (DateOnly?, null = indefinite). A habit is paused on
   date D when `PausedAt != null && (ResumeOn == null || D < ResumeOn)`.
   Storing the pause interval (not just a bool) is what lets streaks
   skip exactly the paused days, including after resuming.
   - Open question: repeated pause/resume cycles overwrite the last
     interval, so older paused days would count against the streak
     again. Acceptable for v1, or keep a `pause_intervals` list?
     Recommendation: single interval for v1, note the limitation.
2. Auto-resume: evaluated lazily on read (visibility check compares
   against today) — no background job needed. On/after `ResumeOn`
   the habit is simply visible again; clear fields on next write.
3. UX entry points: habit form toggle + date picker, and a
   long-press/overflow action on the Today card. Paused habits shown
   in a separate paused section with resume action and dates.
4. MCP: `get_today` excludes paused from pending; `list_habits`
   exposes `pausedAt` / `resumeOn`. No new write tool in v1.

## Phases

### Phase 1 — Model and persistence
- Add `PausedAt` / `ResumeOn` to `Habit`, `HabitFirestoreDto`
  (`paused_at` / `resume_on`), guest/local snapshot, cloud cache,
  and sanitizer round-trips. Defaults null; existing data unchanged.
- Tests: Firestore mapping round-trip, guest snapshot round-trip.

### Phase 2 — Core semantics
- `HabitScheduleHelper`: `IsPausedOnDate(habit, date)`; visibility =
  scheduled && !paused.
- `StreakService` / `WeeklyProgressService` / calendar builders:
  paused days neither count nor break, like unscheduled days.
- Reminder helper: never schedule a paused habit; reschedule on resume.
- Tests: streak across a pause, resume-date boundary (day before /
  day of), weekly target with paused days, TimesPerWeek mode.

### Phase 3 — App UI
- Habit form: pause toggle, optional resume date.
- Today: paused section, resume action, pause action on card.
- Widget snapshot excludes paused habits.
- Manual check: pause with tomorrow's date, verify absent today and
  back tomorrow; indefinite pause + manual resume.

### Phase 4 — MCP mirror
- `semantics.ts`: extend `Habit`, `isVisibleOnDate`, `computeStreak`.
- `store.ts` / `server.ts`: read new fields, exclude paused from
  `get_today`, expose state in `list_habits`.
- Tests in `semantics.test.js` / `tools.test.js`; deploy functions.

## Verification

- `dotnet test` for Core tests; functions test suite green.
- On-device: pause/resume, auto-resume boundary, reminders silent
  while paused, widget updated, MCP `get_today` clean.
- Close #14 only after on-device confirmation.
