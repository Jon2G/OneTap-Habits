# Habit emoji and description

## Issue
#8 — Single emoji as the habit main icon, plus a description field.
https://github.com/Jon2G/OneTap-Habits/issues/8

## Objective
Each habit gets **one single emoji as its main icon** and **a description field**.
Example: emoji 💊, description "tomar pastilla".

## Current state (verified Nov 30, 2026)
- `Habit` (`src/OneTapHabits.Core/Models/Habit.cs`) has no Emoji and no Description
  fields. The emoji currently lives inside the habit `Name` (users type emoji +
  text as the name).
- The widget path already knows about single emojis:
  `HabitNameDisplayHelper.IsSingleEmoji(name)` detects when a name is exactly one
  emoji, and the widget renders it larger (28sp vs 12sp for text).
- The Today page card (`src/Views/TodayPage.xaml`) shows only the name (bold),
  streak and completed count — no icon.
- The habit form (`src/Views/HabitFormPage.xaml`) has no emoji picker and no
  description field.
- Seed habits (`SampleHabitSeed.cs`) are gym + medication, names passed in, no
  emoji fields.

## Design
1. **Model:** add `Habit.Emoji` (string, exactly one grapheme cluster; validate
   with the `IsSingleEmoji`-style check) and `Habit.Description` (string,
   optional).
2. **Persistence:** Firestore + local `guest_data.json` — add the fields, default
   empty. Old documents without the fields read as empty; no store-schema
   migration needed beyond the new fields.
3. **Migration of existing habits:** on load, if `Name` starts with an emoji
   grapheme, move it into `Emoji` and trim it from `Name`. If nothing remains
   after trimming (the name was only the emoji), keep the name as-is and still
   set `Emoji` from it — the card renders the `Emoji` field, so the display is
   the same either way.
4. **Today page card:** the emoji as the leading main icon (large, about the
   28sp the widget already uses for a single emoji), then the name in bold with
   the description underneath it, streak/completed as today.
5. **Habit form:** an emoji picker plus a description entry. The form preview
   shows the card with emoji + description, like the Today page will render it.
6. **Widget:** `WidgetHabitEntry` gets `Emoji`; `WidgetCardBuilder` /
   `WidgetRemoteViewsBuilder` render the emoji icon. Keep using `IsSingleEmoji`
   for backward compatibility with names that still carry an emoji.
7. **Tests:** extend `HabitNameDisplayHelperTests` for the leading-emoji
   extraction; add model validation tests (exactly one emoji, empty description
   allowed).

## Open questions
- Emoji picker: a fixed set of common emojis, or free emoji-keyboard input
  validated to one emoji?
- Description length limit / single line or multiline?
- Should the description also show in the widget, or only the emoji icon?

## Done when
- All acceptance criteria from #8 pass.
- Builds clean; verified on-device on the Pixel 11 (card shows emoji + description,
  form saves both, widget shows the emoji).
