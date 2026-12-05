using OneTapHabits.Services.Widget;
using Xunit;

namespace OneTapHabits.Tests;

public class HabitNameDisplayHelperTests
{
	[Theory]
	[InlineData("💪")]
	[InlineData("  🏋️  ")]
	[InlineData("👨‍👩‍👧")]
	[InlineData("🇺🇸")]
	[InlineData("1️⃣")]
	public void IsSingleEmoji_ReturnsTrue_ForSingleEmojiNames(string name)
	{
		Assert.True(HabitNameDisplayHelper.IsSingleEmoji(name));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("💪 gym")]
	[InlineData("💪💪")]
	[InlineData("Run")]
	[InlineData("12")]
	[InlineData("✓")]
	public void IsSingleEmoji_ReturnsFalse_ForNonSingleEmojiNames(string name)
	{
		Assert.False(HabitNameDisplayHelper.IsSingleEmoji(name));
	}

	[Fact]
	public void IsSingleEmoji_ReturnsFalse_ForNull()
	{
		Assert.False(HabitNameDisplayHelper.IsSingleEmoji(null));
	}

	[Theory]
	[InlineData("💊 tomar pastilla", "💊", "tomar pastilla")]
	[InlineData("💪 gym", "💪", "gym")]
	[InlineData("  🏋️  ", "🏋️", "")]
	[InlineData("👨‍👩‍👧 family", "👨‍👩‍👧", "family")]
	public void TrySplitLeadingEmoji_SplitsLeadingEmoji(
		string name,
		string expectedEmoji,
		string expectedRemainder)
	{
		Assert.True(HabitNameDisplayHelper.TrySplitLeadingEmoji(name, out var emoji, out var remainder));
		Assert.Equal(expectedEmoji, emoji);
		Assert.Equal(expectedRemainder, remainder);
	}

	[Theory]
	[InlineData("Run")]
	[InlineData("")]
	[InlineData("12 water")]
	public void TrySplitLeadingEmoji_ReturnsFalse_WhenNoLeadingEmoji(string name)
	{
		Assert.False(HabitNameDisplayHelper.TrySplitLeadingEmoji(name, out _, out _));
	}

	[Fact]
	public void GetWidgetDisplayText_PrefersEmojiField()
	{
		Assert.Equal("💊", HabitNameDisplayHelper.GetWidgetDisplayText("💊", "Medication"));
		Assert.Equal("Medication", HabitNameDisplayHelper.GetWidgetDisplayText("", "Medication"));
		Assert.True(HabitNameDisplayHelper.ShouldUseLargeWidgetText("💊", "Medication"));
		Assert.False(HabitNameDisplayHelper.ShouldUseLargeWidgetText("", "Medication"));
		Assert.True(HabitNameDisplayHelper.ShouldUseLargeWidgetText("", "💪"));
	}

	[Fact]
	public void GetCardTitle_UsesDescription_WhenNameRepeatsEmoji()
	{
		Assert.Equal("Tomar clorofila", HabitNameDisplayHelper.GetCardTitle("🌿", "🌿", "Tomar clorofila"));
		Assert.Equal("Gym", HabitNameDisplayHelper.GetCardTitle("💪", "Gym", "Push day"));
		Assert.Equal("🌿", HabitNameDisplayHelper.GetCardTitle("🌿", "🌿", ""));
	}

	[Fact]
	public void GetCardDescription_HidesWhenPromotedToTitle()
	{
		Assert.Equal(string.Empty, HabitNameDisplayHelper.GetCardDescription("🌿", "🌿", "Tomar clorofila"));
		Assert.Equal("Push day", HabitNameDisplayHelper.GetCardDescription("💪", "Gym", "Push day"));
	}
}
