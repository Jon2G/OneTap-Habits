using CommunityToolkit.Mvvm.ComponentModel;
using OneTapHabits.Services;

namespace OneTapHabits.ViewModels;

public partial class McpTokenListItem : ObservableObject
{
	public McpTokenListItem(McpTokenInfo info, string activeLabel, string revokedLabel)
	{
		TokenHash = info.TokenHash;
		TokenHashPrefix = info.TokenHashPrefix;
		Label = info.Label;
		CreatedAt = info.CreatedAt;
		Active = info.Active;
		StatusLabel = info.Active ? activeLabel : revokedLabel;
		Summary = $"{info.Label} · {StatusLabel} · {info.TokenHashPrefix}…";
		if (!string.IsNullOrWhiteSpace(info.CreatedAt))
		{
			Summary = $"{Summary} · {info.CreatedAt}";
		}
	}

	public string TokenHash { get; }

	public string TokenHashPrefix { get; }

	public string Label { get; }

	public string? CreatedAt { get; }

	public bool Active { get; }

	public string StatusLabel { get; }

	public string Summary { get; }
}
