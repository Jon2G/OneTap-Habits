using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OneTapHabits.Services;

public sealed class McpTokenService : IMcpTokenService
{
	public const string DefaultEndpoint =
		"https://us-central1-onetap-habits.cloudfunctions.net/mcpTokens";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		PropertyNameCaseInsensitive = true
	};

	private readonly IAuthService _auth;
	private readonly IDiagnosticLogService _diagnosticLog;
	private readonly HttpClient _http;
	private readonly string _endpoint;

	public McpTokenService(
		IAuthService auth,
		IDiagnosticLogService diagnosticLog,
		HttpMessageHandler? handler = null,
		string? endpoint = null)
	{
		_auth = auth;
		_diagnosticLog = diagnosticLog;
		_endpoint = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint;
		_http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
		_http.Timeout = TimeSpan.FromSeconds(30);
	}

	public Task<McpTokenCreateResult> CreateAsync(
		string label = "Muse",
		CancellationToken cancellationToken = default) =>
		PostAsync<McpTokenCreateResult>(
			new { action = "create", label },
			"create",
			cancellationToken);

	public async Task<IReadOnlyList<McpTokenInfo>> ListAsync(
		CancellationToken cancellationToken = default)
	{
		var response = await PostAsync<ListResponse>(
			new { action = "list" },
			"list",
			cancellationToken);
		return response.Tokens ?? [];
	}

	public Task RevokeAsync(string tokenHash, CancellationToken cancellationToken = default) =>
		PostAsync<RevokeResponse>(
			new { action = "revoke", tokenHash },
			"revoke",
			cancellationToken);

	private async Task<T> PostAsync<T>(
		object body,
		string action,
		CancellationToken cancellationToken)
	{
		var forceRefresh = false;
		for (var attempt = 0; attempt < 2; attempt++)
		{
			var idToken = await _auth.GetIdTokenAsync(forceRefresh, cancellationToken);
			using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint);
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", idToken);
			request.Content = JsonContent.Create(body);

			HttpResponseMessage response;
			try
			{
				response = await _http.SendAsync(request, cancellationToken);
			}
			catch (Exception ex)
			{
				_diagnosticLog.LogError("McpTokens", ex, $"HTTP transport failed for {action}.");
				throw;
			}

			var raw = await response.Content.ReadAsStringAsync(cancellationToken);
			if (response.StatusCode == HttpStatusCode.Unauthorized && !forceRefresh)
			{
				_diagnosticLog.LogWarning("McpTokens", $"401 on {action}; refreshing ID token.");
				forceRefresh = true;
				continue;
			}

			if (!response.IsSuccessStatusCode)
			{
				var message = TryReadError(raw) ?? $"HTTP {(int)response.StatusCode}";
				_diagnosticLog.LogWarning(
					"McpTokens",
					$"{action} failed status={(int)response.StatusCode} detail={message}");
				throw new InvalidOperationException(message);
			}

			T? parsed;
			try
			{
				parsed = JsonSerializer.Deserialize<T>(raw, JsonOptions);
			}
			catch (Exception ex)
			{
				_diagnosticLog.LogError("McpTokens", ex, $"Invalid JSON for {action}.");
				throw new InvalidOperationException("Unexpected MCP token response.", ex);
			}

			if (parsed is null)
			{
				throw new InvalidOperationException("Unexpected MCP token response.");
			}

			LogSuccess(action, parsed);
			return parsed;
		}

		throw new InvalidOperationException("MCP token request unauthorized.");
	}

	private void LogSuccess(string action, object parsed)
	{
		switch (parsed)
		{
			case McpTokenCreateResult created:
				_diagnosticLog.LogInfo(
					"McpTokens",
					$"create ok hashPrefix={created.TokenHash[..Math.Min(8, created.TokenHash.Length)]}");
				break;
			case ListResponse list:
				_diagnosticLog.LogInfo("McpTokens", $"list ok count={list.Tokens?.Count ?? 0}");
				break;
			case RevokeResponse revoke:
				_diagnosticLog.LogInfo(
					"McpTokens",
					$"revoke ok hashPrefix={revoke.TokenHash[..Math.Min(8, revoke.TokenHash.Length)]} already={revoke.AlreadyRevoked}");
				break;
			default:
				_diagnosticLog.LogInfo("McpTokens", $"{action} ok");
				break;
		}
	}

	private static string? TryReadError(string raw)
	{
		try
		{
			using var doc = JsonDocument.Parse(raw);
			if (doc.RootElement.TryGetProperty("error", out var error)
			    && error.ValueKind == JsonValueKind.String)
			{
				return error.GetString();
			}
		}
		catch
		{
			// ignore
		}

		return null;
	}

	private sealed class ListResponse
	{
		[JsonPropertyName("tokens")]
		public List<McpTokenInfo>? Tokens { get; set; }
	}

	private sealed class RevokeResponse
	{
		[JsonPropertyName("tokenHash")]
		public string TokenHash { get; set; } = string.Empty;

		[JsonPropertyName("alreadyRevoked")]
		public bool AlreadyRevoked { get; set; }
	}
}
