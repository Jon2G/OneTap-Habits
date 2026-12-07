namespace OneTapHabits.Services.Firebase;

public sealed class FirebaseUserInfo
{
	public required string Uid { get; init; }

	public string? Email { get; init; }
}

public interface IFirebaseAuthGateway
{
	FirebaseUserInfo? CurrentUser { get; }

	Task SignOutAsync(CancellationToken cancellationToken = default);

	/// <summary>Returns a Firebase ID token for the signed-in user.</summary>
	Task<string> GetIdTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
}
