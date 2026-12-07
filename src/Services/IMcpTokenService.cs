using System.Text.Json.Serialization;

namespace OneTapHabits.Services;

public sealed class McpTokenInfo
{
	[JsonPropertyName("tokenHash")]
	public required string TokenHash { get; init; }

	[JsonPropertyName("tokenHashPrefix")]
	public required string TokenHashPrefix { get; init; }

	[JsonPropertyName("label")]
	public required string Label { get; init; }

	[JsonPropertyName("createdAt")]
	public string? CreatedAt { get; init; }

	[JsonPropertyName("revokedAt")]
	public string? RevokedAt { get; init; }

	[JsonPropertyName("active")]
	public bool Active { get; init; }
}

public sealed class McpTokenCreateResult
{
	[JsonPropertyName("token")]
	public required string Token { get; init; }

	[JsonPropertyName("tokenHash")]
	public required string TokenHash { get; init; }

	[JsonPropertyName("label")]
	public required string Label { get; init; }

	[JsonPropertyName("createdAt")]
	public string? CreatedAt { get; init; }
}

public interface IMcpTokenService
{
	Task<McpTokenCreateResult> CreateAsync(
		string label = "Muse",
		CancellationToken cancellationToken = default);

	Task<IReadOnlyList<McpTokenInfo>> ListAsync(CancellationToken cancellationToken = default);

	Task RevokeAsync(string tokenHash, CancellationToken cancellationToken = default);
}
