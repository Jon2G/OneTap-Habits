using System.Globalization;
using System.Text;

namespace OneTapHabits.Services.Widget;

public static class HabitNameDisplayHelper
{
	public const float WidgetDefaultNameTextSizeSp = 12f;
	public const float WidgetSingleEmojiTextSizeSp = 28f;

	public static bool IsSingleEmoji(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}

		var trimmed = name.Trim();
		if (new StringInfo(trimmed).LengthInTextElements != 1)
		{
			return false;
		}

		var grapheme = new StringInfo(trimmed).SubstringByTextElements(0, 1);
		return IsEmojiOnlyGrapheme(grapheme);
	}

	/// <summary>
	/// If <paramref name="name"/> starts with a single emoji grapheme, splits it out.
	/// Remainder is trimmed; when the name was emoji-only, remainder is empty.
	/// </summary>
	public static bool TrySplitLeadingEmoji(string? name, out string emoji, out string remainder)
	{
		emoji = string.Empty;
		remainder = string.Empty;
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}

		var trimmed = name.Trim();
		var info = new StringInfo(trimmed);
		if (info.LengthInTextElements < 1)
		{
			return false;
		}

		var first = info.SubstringByTextElements(0, 1);
		// Require a real emoji presentation (or flag / completed keycap), not a bare digit/#/*.
		if (!IsSingleEmoji(first) || IsBareKeycapBase(first))
		{
			return false;
		}

		emoji = first;
		remainder = info.LengthInTextElements == 1
			? string.Empty
			: info.SubstringByTextElements(1).Trim();
		return true;
	}

	private static bool IsBareKeycapBase(string grapheme)
	{
		var runes = grapheme.EnumerateRunes().ToArray();
		return runes.Length == 1 && IsKeycapBase(runes[0]);
	}

	/// <summary>Widget display: dedicated emoji field, else legacy single-emoji name.</summary>
	public static string GetWidgetDisplayText(string? emoji, string? name)
	{
		if (!string.IsNullOrWhiteSpace(emoji) && IsSingleEmoji(emoji))
		{
			return emoji.Trim();
		}

		return name?.Trim() ?? string.Empty;
	}

	/// <summary>
	/// Today-card title: never repeat the icon emoji as the bold title when Description
	/// already carries the human-readable text.
	/// </summary>
	public static string GetCardTitle(string? emoji, string? name, string? description)
	{
		var trimmedEmoji = emoji?.Trim() ?? string.Empty;
		var trimmedName = name?.Trim() ?? string.Empty;
		var trimmedDescription = description?.Trim() ?? string.Empty;

		if (!string.IsNullOrEmpty(trimmedEmoji)
		    && (string.IsNullOrEmpty(trimmedName)
		        || string.Equals(trimmedName, trimmedEmoji, StringComparison.Ordinal)
		        || IsSingleEmoji(trimmedName)))
		{
			return !string.IsNullOrEmpty(trimmedDescription) ? trimmedDescription : trimmedName;
		}

		return trimmedName;
	}

	/// <summary>
	/// Secondary card line; empty when Description was promoted into the title to avoid duplicates.
	/// </summary>
	public static string GetCardDescription(string? emoji, string? name, string? description)
	{
		var trimmedDescription = description?.Trim() ?? string.Empty;
		if (string.IsNullOrEmpty(trimmedDescription))
		{
			return string.Empty;
		}

		var title = GetCardTitle(emoji, name, description);
		return string.Equals(trimmedDescription, title, StringComparison.Ordinal)
			? string.Empty
			: trimmedDescription;
	}

	public static bool ShouldUseLargeWidgetText(string? emoji, string? name) =>
		(!string.IsNullOrWhiteSpace(emoji) && IsSingleEmoji(emoji)) || IsSingleEmoji(name);

	private static bool IsEmojiOnlyGrapheme(string grapheme)
	{
		var hasPrimaryEmoji = false;

		foreach (var rune in grapheme.EnumerateRunes())
		{
			if (IsEmojiJoinerOrModifier(rune))
			{
				continue;
			}

			if (IsRegionalIndicator(rune) || IsKeycapBase(rune) || IsEmojiPresentationRune(rune))
			{
				hasPrimaryEmoji = true;
				continue;
			}

			return false;
		}

		return hasPrimaryEmoji;
	}

	private static bool IsEmojiJoinerOrModifier(Rune rune) =>
		rune.Value is 0xFE0F or 0x200D or 0x20E3
		or >= 0x1F3FB and <= 0x1F3FF;

	private static bool IsRegionalIndicator(Rune rune) =>
		rune.Value is >= 0x1F1E6 and <= 0x1F1FF;

	private static bool IsKeycapBase(Rune rune) =>
		rune.Value is >= 0x30 and <= 0x39 or 0x23 or 0x2A;

	private static bool IsEmojiPresentationRune(Rune rune)
	{
		var value = rune.Value;
		if (value is >= 0x1F300 and <= 0x1FAFF)
		{
			return true;
		}

		if (value is >= 0x2600 and <= 0x26FF)
		{
			return true;
		}

		if (value is >= 0x2700 and <= 0x27BF)
		{
			return value is not (0x2713 or 0x2714);
		}

		return value is >= 0x2300 and <= 0x23FF or >= 0x2B50 and <= 0x2B55;
	}
}
