using OneTapHabits.Models;
using OneTapHabits.Services;
using Xunit;

namespace OneTapHabits.Tests;

public class HabitEmojiMigrationHelperTests
{
	[Fact]
	public void TryMigrateHabit_MovesLeadingEmojiAndKeepsRemainderAsName()
	{
		var habit = new Habit { Name = "💊 tomar pastilla", Emoji = string.Empty };

		Assert.True(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("💊", habit.Emoji);
		Assert.Equal("tomar pastilla", habit.Name);
	}

	[Fact]
	public void TryMigrateHabit_KeepsEmojiAsName_WhenNameWasEmojiOnly_AndNoDescription()
	{
		var habit = new Habit { Name = "🏋️", Emoji = string.Empty };

		Assert.True(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("🏋️", habit.Emoji);
		Assert.Equal("🏋️", habit.Name);
	}

	[Fact]
	public void TryMigrateHabit_PromotesDescription_WhenNameIsEmojiOnly()
	{
		var habit = new Habit
		{
			Name = "🌿",
			Emoji = string.Empty,
			Description = "Tomar clorofila"
		};

		Assert.True(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("🌿", habit.Emoji);
		Assert.Equal("Tomar clorofila", habit.Name);
		Assert.Equal(string.Empty, habit.Description);
	}

	[Fact]
	public void TryMigrateHabit_PromotesDescription_WhenEmojiAlreadySetAndNameRepeatsIcon()
	{
		var habit = new Habit
		{
			Name = "💊",
			Emoji = "💊",
			Description = "Tomar luvox"
		};

		Assert.True(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("💊", habit.Emoji);
		Assert.Equal("Tomar luvox", habit.Name);
		Assert.Equal(string.Empty, habit.Description);
	}

	[Fact]
	public void TryMigrateHabit_StripsMatchingLeadingEmojiFromName()
	{
		var habit = new Habit { Name = "💊 leftover", Emoji = "💊" };

		Assert.True(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("💊", habit.Emoji);
		Assert.Equal("leftover", habit.Name);
	}

	[Fact]
	public void TryMigrateHabit_NoOp_WhenEmojiAlreadySetWithDifferentLeadingEmoji()
	{
		var habit = new Habit { Name = "💊 leftover", Emoji = "💪" };

		Assert.False(HabitEmojiMigrationHelper.TryMigrateHabit(habit));
		Assert.Equal("💪", habit.Emoji);
		Assert.Equal("💊 leftover", habit.Name);
	}

	[Fact]
	public void TryMigrateLeadingEmojis_MigratesOnlyEligibleHabits()
	{
		var habits = new List<Habit>
		{
			new() { Id = "1", Name = "💊 meds", Emoji = string.Empty },
			new() { Id = "2", Name = "Run", Emoji = string.Empty },
			new() { Id = "3", Name = "💪 gym", Emoji = "🎯" }
		};

		Assert.True(HabitEmojiMigrationHelper.TryMigrateLeadingEmojis(habits));
		Assert.Equal("💊", habits[0].Emoji);
		Assert.Equal("meds", habits[0].Name);
		Assert.Equal(string.Empty, habits[1].Emoji);
		Assert.Equal("Run", habits[1].Name);
		Assert.Equal("🎯", habits[2].Emoji);
		Assert.Equal("💪 gym", habits[2].Name);
	}
}
