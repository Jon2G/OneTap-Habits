using OneTapHabits.Models;

namespace OneTapHabits;

public static class SampleHabitSeed
{
	public static IReadOnlyList<Habit> Create(
		string gymName,
		string medicationName,
		string? gymDescription = null,
		string? medicationDescription = null)
	{
		var createdAt = DateTimeOffset.UtcNow;

		return
		[
			new Habit
			{
				Id = Guid.NewGuid().ToString("N"),
				Name = gymName,
				Emoji = "🏋️",
				Description = gymDescription ?? string.Empty,
				ColorHex = "#F97316",
				ShowInWidget = true,
				TargetDays = [1, 2, 3, 4, 5, 6, 7],
				SortOrder = 0,
				CreatedAt = createdAt,
				IsActive = true
			},
			new Habit
			{
				Id = Guid.NewGuid().ToString("N"),
				Name = medicationName,
				Emoji = "💊",
				Description = medicationDescription ?? string.Empty,
				ColorHex = "#3B82F6",
				ShowInWidget = true,
				TargetDays = [1, 2, 3, 4, 5, 6, 7],
				SortOrder = 1,
				CreatedAt = createdAt,
				IsActive = true
			}
		];
	}
}
