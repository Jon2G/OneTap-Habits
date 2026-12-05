# Habit emoji and description

## Issue
#8 — Single emoji as the habit main icon, plus a description field.
https://github.com/Jon2G/OneTap-Habits/issues/8

## Objective
Each habit gets **one single emoji as its main icon** and **a description field**.
Example: emoji 💊, description "tomar pastilla".

## Decisions (locked)
- Emoji input: **fixed common-emoji grid** (validated to exactly one emoji grapheme)
- Description: **single-line**, **max 80** characters, optional
- Widget: **emoji icon only** (no description); falls back to name / legacy single-emoji name sizing

## Current state
Implemented on branch `feat/habit-emoji-description`:
- `Habit.Emoji` / `Habit.Description` on the model + Firestore / Windows / guest / cloud cache
- Lazy migration via `HabitEmojiMigrationHelper` + `HabitNameDisplayHelper.TrySplitLeadingEmoji`
- Today card shows emoji + description; habit form has emoji grid + description entry
- Widgets prefer `Emoji` for large icon text; MCP functions include the new fields

## Done when
- [x] A habit can have exactly one emoji as its main icon; the card shows it.
- [x] A habit can have a description (max 80); the card shows it.
- [x] Creating/editing a habit lets the user pick the emoji and write the description.
- [x] Existing habits with a leading emoji in the name migrate into `Emoji`.
- [x] Widget shows the emoji icon (or name when no emoji).
- [ ] On-device verification on Pixel (card, form, widget).
