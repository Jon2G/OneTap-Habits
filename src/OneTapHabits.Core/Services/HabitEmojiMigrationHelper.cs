using OneTapHabits.Models;
using OneTapHabits.Services.Widget;

namespace OneTapHabits.Services;

/// <summary>
/// Lazy one-time migration: move a leading emoji grapheme from <see cref="Habit.Name"/>
/// into <see cref="Habit.Emoji"/> when Emoji is still empty.
/// </summary>
public static class HabitEmojiMigrationHelper
{
	public static bool TryMigrateLeadingEmojis(IList<Habit> habits)
	{
		var changed = false;
		foreach (var habit in habits)
		{
			if (TryMigrateHabit(habit))
			{
				changed = true;
			}
		}

		return changed;
	}

	public static bool TryMigrateHabit(Habit habit)
	{
		if (!string.IsNullOrWhiteSpace(habit.Emoji))
		{
			return false;
		}

		if (!HabitNameDisplayHelper.TrySplitLeadingEmoji(habit.Name, out var emoji, out var remainder))
		{
			return false;
		}

		habit.Emoji = emoji;
		// Keep Name as the emoji when it was emoji-only so titles never go blank.
		habit.Name = string.IsNullOrWhiteSpace(remainder) ? emoji : remainder;
		return true;
	}
}
