using OneTapHabits.Services.Firebase;

namespace OneTapHabits.Services;

public sealed class AuthService : IAuthService
{
	private readonly IFirebaseAuthGateway _firebaseAuth;
	private readonly IGoogleSignInService _googleSignInService;
	private readonly IGuestDataSyncService _guestDataSyncService;
	private readonly ILocalCloudStore _cloudStore;

	public AuthService(
		IFirebaseAuthGateway firebaseAuth,
		IGoogleSignInService googleSignInService,
		IGuestDataSyncService guestDataSyncService,
		ILocalCloudStore cloudStore)
	{
		_firebaseAuth = firebaseAuth;
		_googleSignInService = googleSignInService;
		_guestDataSyncService = guestDataSyncService;
		_cloudStore = cloudStore;
	}

	public bool IsSignedIn => _firebaseAuth.CurrentUser is not null;

	public string? UserId => _firebaseAuth.CurrentUser?.Uid;

	public string? UserEmail => _firebaseAuth.CurrentUser?.Email;

	public async Task<SignInConflictInfo> SignInWithGoogleAsync()
	{
		await _googleSignInService.AuthenticateAsync();
		return await _guestDataSyncService.EvaluateSignInConflictAsync();
	}

	public Task CompleteSignInAsync(SignInDataResolution resolution) =>
		_guestDataSyncService.ApplySignInResolutionAsync(resolution);

	public Task AbortSignInAsync() => _firebaseAuth.SignOutAsync();

	public async Task SignOutToGuestAsync()
	{
		if (IsSignedIn)
		{
			var userId = UserId;
			await _guestDataSyncService.DownloadCloudDataToGuestAsync();
			if (!string.IsNullOrEmpty(userId))
			{
				await _cloudStore.ClearForUserAsync(userId);
			}

			await _firebaseAuth.SignOutAsync();
		}
	}

	public Task<string> GetIdTokenAsync(
		bool forceRefresh = false,
		CancellationToken cancellationToken = default)
	{
		if (!IsSignedIn)
		{
			throw new InvalidOperationException("Not signed in.");
		}

		return _firebaseAuth.GetIdTokenAsync(forceRefresh, cancellationToken);
	}
}
