using OneTapHabits.Models;
using OneTapHabits.Services.Widget;

namespace OneTapHabits.Services;

/// <summary>
/// Lazy one-time migration: move a leading emoji grapheme from <see cref="Habit.Name"/>
/// into <see cref="Habit.Emoji"/> when Emoji is still empty, and stop repeating the icon
/// as the card title when Description already holds the human-readable text.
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
		var changed = false;

		if (string.IsNullOrWhiteSpace(habit.Emoji))
		{
			if (HabitNameDisplayHelper.TrySplitLeadingEmoji(habit.Name, out var emoji, out var remainder))
			{
				habit.Emoji = emoji;
				habit.Name = string.IsNullOrWhiteSpace(remainder) ? emoji : remainder;
				changed = true;
			}
		}

		if (TryPromoteDescriptionOverEmojiName(habit))
		{
			changed = true;
		}
		else if (TryStripMatchingLeadingEmojiFromName(habit))
		{
			changed = true;
		}

		return changed;
	}

	/// <summary>
	/// When Name is only the icon (or equals Emoji) and Description has text, use Description
	/// as the title so the card does not show the emoji twice.
	/// </summary>
	private static bool TryPromoteDescriptionOverEmojiName(Habit habit)
	{
		var emoji = habit.Emoji?.Trim() ?? string.Empty;
		var name = habit.Name?.Trim() ?? string.Empty;
		var description = habit.Description?.Trim() ?? string.Empty;

		if (string.IsNullOrEmpty(emoji) || string.IsNullOrEmpty(description))
		{
			return false;
		}

		if (!IsEmojiOnlyTitle(name, emoji))
		{
			return false;
		}

		habit.Name = description;
		habit.Description = string.Empty;
		return true;
	}

	private static bool TryStripMatchingLeadingEmojiFromName(Habit habit)
	{
		var emoji = habit.Emoji?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(emoji))
		{
			return false;
		}

		if (!HabitNameDisplayHelper.TrySplitLeadingEmoji(habit.Name, out var leading, out var remainder))
		{
			return false;
		}

		if (!string.Equals(leading, emoji, StringComparison.Ordinal))
		{
			return false;
		}

		if (string.IsNullOrWhiteSpace(remainder))
		{
			return false;
		}

		habit.Name = remainder;
		return true;
	}

	private static bool IsEmojiOnlyTitle(string name, string emoji) =>
		string.IsNullOrEmpty(name)
		|| string.Equals(name, emoji, StringComparison.Ordinal)
		|| HabitNameDisplayHelper.IsSingleEmoji(name);
}
