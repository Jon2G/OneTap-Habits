using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using OneTapHabits.Messages;
using OneTapHabits.Services;
using OneTapHabits.Services.Widget;

namespace OneTapHabits.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
	private const string CreatorName = "Jonathan Eduardo García García";
	private const string RepositoryUrl = "https://github.com/Jon2G/OneTap-Habits";

	private readonly IAuthService _authService;
	private readonly IGoogleSignInService _googleSignInService;
	private readonly ILocalizationService _localization;
	private readonly IWidgetRefreshService _widgetRefresh;
	private readonly IThemeService _themeService;
	private readonly IWidgetAppearanceService _widgetAppearance;
	private readonly UpdateCoordinator _updateCoordinator;
	private readonly IDiagnosticLogService _diagnosticLog;
	private readonly ICloudRestoreService _cloudRestore;
	private readonly IAppStartupService _appStartup;
	private readonly IMcpTokenService _mcpTokens;
	private bool _suppressStartupToggle;

	[ObservableProperty]
	private string? accountMessage;

	[ObservableProperty]
	private string? accountErrorMessage;

	[ObservableProperty]
	private bool isGoogleSignInBusy;

	[ObservableProperty]
	private bool isRestoreCloudBusy;

	[ObservableProperty]
	private bool isMcpTokenBusy;

	[ObservableProperty]
	private string? plaintextMcpToken;

	[ObservableProperty]
	private bool startWithWindows;

	[ObservableProperty]
	private bool isStartupToggleBusy;

	[ObservableProperty]
	private string? startupErrorMessage;

	public SettingsViewModel(
		IAuthService authService,
		IGoogleSignInService googleSignInService,
		ILocalizationService localization,
		IWidgetRefreshService widgetRefresh,
		IThemeService themeService,
		IWidgetAppearanceService widgetAppearance,
		UpdateCoordinator updateCoordinator,
		IDiagnosticLogService diagnosticLog,
		ICloudRestoreService cloudRestore,
		IAppStartupService appStartup,
		IMcpTokenService mcpTokens)
	{
		_authService = authService;
		_googleSignInService = googleSignInService;
		_localization = localization;
		_widgetRefresh = widgetRefresh;
		_themeService = themeService;
		_widgetAppearance = widgetAppearance;
		_updateCoordinator = updateCoordinator;
		_diagnosticLog = diagnosticLog;
		_cloudRestore = cloudRestore;
		_appStartup = appStartup;
		_mcpTokens = mcpTokens;
	}

	public ObservableCollection<McpTokenListItem> McpTokenItems { get; } = new();

	public INavigation? Navigation { get; set; }

	public Page? HostPage { get; set; }

	public string Title => _localization.Get("Settings");
	public string AccountSectionTitle => _localization.Get("AccountSection");
	public string LanguageLabel => _localization.Get("Language");
	public string ThemeLabel => _localization.Get("Theme");
	public string LanguageEnglishLabel => _localization.Get("LanguageEnglish");
	public string LanguageSpanishLabel => _localization.Get("LanguageSpanish");
	public string ThemeSystemLabel => _themeService.GetLabel(ThemePreference.System);
	public string ThemeLightLabel => _themeService.GetLabel(ThemePreference.Light);
	public string ThemeDarkLabel => _themeService.GetLabel(ThemePreference.Dark);
	public string SignOutLabel => _localization.Get("SignOut");
	public string GoogleSignInLabel => _localization.Get("GoogleSignIn");
	public string GuestAccountDescription => _localization.Get("GuestAccountDescription");
	public string SignedInAsLabel => _localization.Get("SignedInAs");
	public string AboutSectionTitle => _localization.Get("AboutSection");
	public string AppVersionLabel => $"{_localization.Get("AppTitle")} v{AppInfo.VersionString}";
	public string CreatedByLabel => string.Format(_localization.Get("CreatedBy"), CreatorName);
	public string ViewSourceLabel => _localization.Get("ViewSourceOnGitHub");
	public string LicenseLabel => _localization.Get("MitLicense");
	public string CheckForUpdatesLabel => _localization.Get("CheckForUpdates");
	public string ExportDiagnosticLogsLabel => _localization.Get("ExportDiagnosticLogs");
	public string RestoreCloudBackupLabel => _localization.Get("RestoreCloudBackup");
	public string McpTokenSectionTitle => _localization.Get("McpTokenSection");
	public string McpTokenHint => _localization.Get("McpTokenHint");
	public string McpTokenCreateLabel => _localization.Get("McpTokenCreate");
	public string McpTokenCopyLabel => _localization.Get("McpTokenCopy");
	public string McpTokenHideLabel => _localization.Get("McpTokenHide");
	public string McpTokenRevokeLabel => _localization.Get("McpTokenRevoke");
	public string McpTokenEmptyLabel => _localization.Get("McpTokenEmpty");
	public bool IsCheckForUpdatesSupported => DeviceInfo.Platform == DevicePlatform.Android;
	public string WidgetSectionTitle => _localization.Get("WidgetSection");
	public string WidgetTintLabel => _localization.Get("WidgetTintLabel");
	public string WidgetTintSubtleLabel => _widgetAppearance.GetLabel(WidgetTintStrength.Subtle);
	public string WidgetTintMediumLabel => _widgetAppearance.GetLabel(WidgetTintStrength.Medium);
	public string WidgetTintStrongLabel => _widgetAppearance.GetLabel(WidgetTintStrength.Strong);
	public bool IsWidgetSettingsSupported => DeviceInfo.Platform == DevicePlatform.Android;
	public bool IsWindowsStartupSupported => _appStartup.IsSupported;
	public string StartWithWindowsLabel => _localization.Get("StartWithWindows");
	public string StartWithWindowsHint => _localization.Get("StartWithWindowsHint");
	public bool HasStartupError => !string.IsNullOrWhiteSpace(StartupErrorMessage);

	public bool IsGuest => _authService.IsGuest;
	public bool IsSignedIn => _authService.IsSignedIn;
	public bool IsGoogleSignInSupported => _googleSignInService.IsSupported;
	public bool CanUseGoogleSignIn => IsGoogleSignInSupported && !IsGoogleSignInBusy;
	public bool CanRestoreCloudBackup => IsSignedIn && !IsRestoreCloudBusy;
	public bool CanManageMcpTokens => IsSignedIn && !IsMcpTokenBusy;
	public bool HasPlaintextMcpToken => !string.IsNullOrWhiteSpace(PlaintextMcpToken);
	public bool HasMcpTokenItems => McpTokenItems.Count > 0;
	public bool ShowMcpTokenEmpty => IsSignedIn && !IsMcpTokenBusy && !HasMcpTokenItems;
	public bool HasAccountError => !string.IsNullOrWhiteSpace(AccountErrorMessage);
	public string? SignedInEmail => _authService.UserEmail;

	public bool IsEnglishSelected => _localization.CurrentCultureName == "en";
	public bool IsSpanishSelected => _localization.CurrentCultureName == "es";
	public bool IsThemeSystemSelected => _themeService.CurrentPreference == ThemePreference.System;
	public bool IsThemeLightSelected => _themeService.CurrentPreference == ThemePreference.Light;
	public bool IsThemeDarkSelected => _themeService.CurrentPreference == ThemePreference.Dark;
	public bool IsWidgetTintSubtleSelected => _widgetAppearance.CurrentTint == WidgetTintStrength.Subtle;
	public bool IsWidgetTintMediumSelected => _widgetAppearance.CurrentTint == WidgetTintStrength.Medium;
	public bool IsWidgetTintStrongSelected => _widgetAppearance.CurrentTint == WidgetTintStrength.Strong;

	partial void OnIsGoogleSignInBusyChanged(bool value)
	{
		OnPropertyChanged(nameof(CanUseGoogleSignIn));
	}

	partial void OnIsRestoreCloudBusyChanged(bool value) =>
		OnPropertyChanged(nameof(CanRestoreCloudBackup));

	partial void OnIsMcpTokenBusyChanged(bool value)
	{
		OnPropertyChanged(nameof(CanManageMcpTokens));
		OnPropertyChanged(nameof(ShowMcpTokenEmpty));
	}

	partial void OnPlaintextMcpTokenChanged(string? value) =>
		OnPropertyChanged(nameof(HasPlaintextMcpToken));

	partial void OnAccountErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasAccountError));

	partial void OnStartupErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasStartupError));

	partial void OnStartWithWindowsChanged(bool value)
	{
		if (_suppressStartupToggle || !_appStartup.IsSupported || IsStartupToggleBusy)
		{
			return;
		}

		_ = ApplyStartupPreferenceAsync(value);
	}

	public void RefreshChoices()
	{
		NotifyChoicePropertiesChanged();
		_ = RefreshStartupStateAsync();
	}

	public void RefreshAccountState()
	{
		NotifyAccountPropertiesChanged();
		OnPropertyChanged(nameof(CanUseGoogleSignIn));
		_ = RefreshMcpTokensAsync();
	}

	private async Task RefreshStartupStateAsync()
	{
		if (!_appStartup.IsSupported)
		{
			return;
		}

		try
		{
			var enabled = await _appStartup.GetEnabledAsync();
			_suppressStartupToggle = true;
			StartWithWindows = enabled;
			StartupErrorMessage = null;
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("Startup", ex, "Failed to read startup task state.");
			StartupErrorMessage = _localization.Get("StartWithWindowsError");
		}
		finally
		{
			_suppressStartupToggle = false;
		}
	}

	private async Task ApplyStartupPreferenceAsync(bool enabled)
	{
		IsStartupToggleBusy = true;
		StartupErrorMessage = null;
		try
		{
			var result = await _appStartup.SetEnabledAsync(enabled);
			_suppressStartupToggle = true;
			StartWithWindows = result;
			if (enabled && !result)
			{
				StartupErrorMessage = _localization.Get("StartWithWindowsError");
			}
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("Startup", ex, "Failed to change startup task state.");
			_suppressStartupToggle = true;
			StartWithWindows = !enabled;
			StartupErrorMessage = _localization.Get("StartWithWindowsError");
		}
		finally
		{
			_suppressStartupToggle = false;
			IsStartupToggleBusy = false;
		}
	}

	[RelayCommand]
	private void SetEnglish()
	{
		_localization.SetCulture("en");
		NotifyLocalizedPropertiesChanged();
		NotifyChoicePropertiesChanged();
	}

	[RelayCommand]
	private void SetSpanish()
	{
		_localization.SetCulture("es");
		NotifyLocalizedPropertiesChanged();
		NotifyChoicePropertiesChanged();
	}

	[RelayCommand]
	private void SetThemeSystem() => ApplyTheme(ThemePreference.System);

	[RelayCommand]
	private void SetThemeLight() => ApplyTheme(ThemePreference.Light);

	[RelayCommand]
	private void SetThemeDark() => ApplyTheme(ThemePreference.Dark);

	[RelayCommand]
	private async Task SetWidgetTintSubtleAsync() => await ApplyWidgetTintAsync(WidgetTintStrength.Subtle);

	[RelayCommand]
	private async Task SetWidgetTintMediumAsync() => await ApplyWidgetTintAsync(WidgetTintStrength.Medium);

	[RelayCommand]
	private async Task SetWidgetTintStrongAsync() => await ApplyWidgetTintAsync(WidgetTintStrength.Strong);

	[RelayCommand]
	private async Task GoogleSignInAsync()
	{
		if (IsGoogleSignInBusy)
		{
			return;
		}

		try
		{
			AccountErrorMessage = null;
			AccountMessage = null;
			IsGoogleSignInBusy = true;
			_diagnosticLog.LogInfo("GoogleSignIn", "Starting Google sign-in flow.");

			var conflict = await _authService.SignInWithGoogleAsync();
			_diagnosticLog.LogInfo(
				"GoogleSignIn",
				$"Firebase auth OK. NeedsUserChoice={conflict.NeedsUserChoice}, Auto={conflict.AutoResolution}, LocalHabits={conflict.LocalHabitCount}, CloudHabits={conflict.CloudHabitCount}");

			var resolution = await ResolveSignInConflictAsync(conflict);
			_diagnosticLog.LogInfo("GoogleSignIn", $"Applying resolution: {resolution}");

			await _authService.CompleteSignInAsync(resolution);
			_diagnosticLog.LogInfo("GoogleSignIn", "Sign-in resolution applied.");
			NotifyAccountPropertiesChanged();
			WeakReferenceMessenger.Default.Send(new AuthChangedMessage());

			try
			{
				await _widgetRefresh.RefreshAsync();
				_diagnosticLog.LogInfo("GoogleSignIn", "Widget refresh completed.");
			}
			catch (Exception widgetEx)
			{
				_diagnosticLog.LogError("GoogleSignIn", widgetEx, "Widget refresh failed after sign-in.");
			}

			AccountMessage = _localization.Get("SyncSuccess");
			_diagnosticLog.LogInfo("GoogleSignIn", "Sign-in flow completed successfully.");
		}
		catch (OperationCanceledException)
		{
			_diagnosticLog.LogWarning("GoogleSignIn", "Sign-in canceled by user.");
			await _authService.AbortSignInAsync();
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("GoogleSignIn", ex, "Sign-in flow failed.");
			await _authService.AbortSignInAsync();
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
		}
		finally
		{
			IsGoogleSignInBusy = false;
		}
	}

	private async Task<SignInDataResolution> ResolveSignInConflictAsync(SignInConflictInfo conflict)
	{
		if (!conflict.NeedsUserChoice)
		{
			return conflict.AutoResolution
				?? throw new InvalidOperationException("Sign-in conflict missing auto resolution.");
		}

		return await MainThread.InvokeOnMainThreadAsync(async () =>
		{
			var page = ResolveDialogPage()
				?? throw new InvalidOperationException("No page available for sign-in conflict dialog.");

			var message = conflict.CloudHasData
				? string.Format(
					_localization.Get("SignInConflictMessage"),
					conflict.CloudHabitCount,
					conflict.LocalHabitCount)
				: string.Format(
					_localization.Get("SignInConflictMessageEmptyCloud"),
					conflict.LocalHabitCount);

			var useThisDevice = await page.DisplayAlert(
				_localization.Get("SignInConflictTitle"),
				message,
				_localization.Get("SignInConflictUseThisDevice"),
				_localization.Get("SignInConflictKeepCloud"));

			return useThisDevice
				? SignInDataResolution.UseThisDevice
				: SignInDataResolution.KeepCloud;
		});
	}

	private Page? ResolveDialogPage()
	{
		if (HostPage is not null)
		{
			return HostPage;
		}

		if (Shell.Current?.CurrentPage is Page shellPage)
		{
			return shellPage;
		}

		return Application.Current?.Windows.FirstOrDefault()?.Page;
	}

	[RelayCommand]
	private async Task RestoreCloudBackupAsync()
	{
		if (IsRestoreCloudBusy || !IsSignedIn)
		{
			return;
		}

		var page = ResolveDialogPage();
		if (page is null)
		{
			return;
		}

		var confirmed = await MainThread.InvokeOnMainThreadAsync(() =>
			page.DisplayAlert(
				_localization.Get("RestoreCloudBackupTitle"),
				_localization.Get("RestoreCloudBackupMessage"),
				_localization.Get("RestoreCloudBackupConfirm"),
				_localization.Get("RestoreCloudBackupCancel")));

		if (!confirmed)
		{
			return;
		}

		try
		{
			AccountErrorMessage = null;
			AccountMessage = null;
			IsRestoreCloudBusy = true;
			_diagnosticLog.LogInfo("CloudRestore", "Restore cloud backup requested from Settings.");

			var result = await _cloudRestore.UploadLocalCacheToCloudAsync();
			AccountMessage = string.Format(
				_localization.Get("RestoreCloudBackupSuccess"),
				result.HabitsUploaded,
				result.LogsUploaded);
			_diagnosticLog.LogInfo(
				"CloudRestore",
				$"Settings restore succeeded habits={result.HabitsUploaded} logs={result.LogsUploaded}.");
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("CloudRestore", ex, "Settings restore failed.");
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
		}
		finally
		{
			IsRestoreCloudBusy = false;
		}
	}

	[RelayCommand]
	private async Task SignOutAsync()
	{
		try
		{
			AccountErrorMessage = null;
			AccountMessage = null;
			await _authService.SignOutToGuestAsync();
			await _widgetRefresh.RefreshAsync();
			ClearMcpTokenState();
			AccountMessage = _localization.Get("SignedOutToGuest");
			NotifyAccountPropertiesChanged();
			WeakReferenceMessenger.Default.Send(new AuthChangedMessage());
		}
		catch (Exception ex)
		{
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
		}
	}

	[RelayCommand]
	private async Task CreateMcpTokenAsync()
	{
		if (IsMcpTokenBusy || !IsSignedIn)
		{
			return;
		}

		try
		{
			AccountErrorMessage = null;
			AccountMessage = null;
			IsMcpTokenBusy = true;
			_diagnosticLog.LogInfo("McpTokens", "Create token requested from Settings.");
			var created = await _mcpTokens.CreateAsync("Muse");
			PlaintextMcpToken = created.Token;
			AccountMessage = _localization.Get("McpTokenCreated");
			await LoadMcpTokenItemsAsync();
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("McpTokens", ex, "Create token failed.");
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
			if (string.IsNullOrWhiteSpace(AccountErrorMessage))
			{
				AccountErrorMessage = _localization.Get("McpTokenFailed");
			}
		}
		finally
		{
			IsMcpTokenBusy = false;
		}
	}

	[RelayCommand]
	private async Task CopyMcpTokenAsync()
	{
		if (string.IsNullOrWhiteSpace(PlaintextMcpToken))
		{
			return;
		}

		await Clipboard.Default.SetTextAsync(PlaintextMcpToken);
		AccountMessage = _localization.Get("McpTokenCopied");
	}

	[RelayCommand]
	private void DismissPlaintextMcpToken()
	{
		PlaintextMcpToken = null;
	}

	[RelayCommand]
	private async Task RefreshMcpTokensAsync()
	{
		if (!IsSignedIn)
		{
			ClearMcpTokenState();
			return;
		}

		if (IsMcpTokenBusy)
		{
			return;
		}

		try
		{
			IsMcpTokenBusy = true;
			AccountErrorMessage = null;
			await LoadMcpTokenItemsAsync();
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("McpTokens", ex, "List tokens failed.");
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
			if (string.IsNullOrWhiteSpace(AccountErrorMessage))
			{
				AccountErrorMessage = _localization.Get("McpTokenFailed");
			}
		}
		finally
		{
			IsMcpTokenBusy = false;
		}
	}

	[RelayCommand]
	private async Task RevokeMcpTokenAsync(McpTokenListItem? item)
	{
		if (item is null || !item.Active || IsMcpTokenBusy || !IsSignedIn)
		{
			return;
		}

		var page = ResolveDialogPage();
		if (page is null)
		{
			return;
		}

		var confirmed = await MainThread.InvokeOnMainThreadAsync(() =>
			page.DisplayAlert(
				_localization.Get("McpTokenRevokeConfirmTitle"),
				_localization.Get("McpTokenRevokeConfirmMessage"),
				_localization.Get("McpTokenRevokeConfirm"),
				_localization.Get("McpTokenRevokeCancel")));
		if (!confirmed)
		{
			return;
		}

		try
		{
			AccountErrorMessage = null;
			AccountMessage = null;
			IsMcpTokenBusy = true;
			_diagnosticLog.LogInfo(
				"McpTokens",
				$"Revoke requested hashPrefix={item.TokenHashPrefix}");
			await _mcpTokens.RevokeAsync(item.TokenHash);
			PlaintextMcpToken = null;
			await LoadMcpTokenItemsAsync();
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("McpTokens", ex, "Revoke token failed.");
			AccountErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
			if (string.IsNullOrWhiteSpace(AccountErrorMessage))
			{
				AccountErrorMessage = _localization.Get("McpTokenFailed");
			}
		}
		finally
		{
			IsMcpTokenBusy = false;
		}
	}

	private async Task LoadMcpTokenItemsAsync()
	{
		var items = await _mcpTokens.ListAsync();
		McpTokenItems.Clear();
		foreach (var info in items)
		{
			McpTokenItems.Add(
				new McpTokenListItem(
					info,
					_localization.Get("McpTokenActive"),
					_localization.Get("McpTokenRevoked")));
		}

		OnPropertyChanged(nameof(HasMcpTokenItems));
		OnPropertyChanged(nameof(ShowMcpTokenEmpty));
	}

	private void ClearMcpTokenState()
	{
		PlaintextMcpToken = null;
		McpTokenItems.Clear();
		OnPropertyChanged(nameof(HasMcpTokenItems));
		OnPropertyChanged(nameof(ShowMcpTokenEmpty));
	}

	[RelayCommand]
	private async Task ExportDiagnosticLogsAsync()
	{
		try
		{
			AccountErrorMessage = null;
			_diagnosticLog.LogInfo("Diagnostics", "Export requested from Settings.");
			await _diagnosticLog.ExportAndShareAsync(BuildDiagnosticContext());
		}
		catch (Exception ex)
		{
			_diagnosticLog.LogError("Diagnostics", ex, "Export failed.");
			AccountErrorMessage = _localization.Get("ExportDiagnosticLogsFailed");
		}
	}

	private DiagnosticExportContext BuildDiagnosticContext() => new()
	{
		AppVersion = AppInfo.VersionString,
		BuildString = AppInfo.BuildString,
		Platform = DeviceInfo.Platform.ToString(),
		PlatformVersion = DeviceInfo.VersionString,
		Culture = _localization.CurrentCultureName,
		AuthState = IsSignedIn ? "SignedIn" : "Guest",
		UserIdHint = MaskUserId(_authService.UserId)
	};

	private static string? MaskUserId(string? userId) =>
		string.IsNullOrWhiteSpace(userId)
			? null
			: userId.Length <= 8
				? $"{userId}..."
				: $"{userId[..8]}...";

	[RelayCommand]
	private async Task OpenRepositoryAsync()
	{
		await Launcher.Default.OpenAsync(RepositoryUrl);
	}

	[RelayCommand]
	private async Task CheckForUpdatesAsync()
	{
		if (Navigation is null)
		{
			return;
		}

		await _updateCoordinator.CheckForUpdatesAsync(Navigation, manual: true);
	}

	private void ApplyTheme(ThemePreference preference)
	{
		_themeService.SetTheme(preference);
		OnPropertyChanged(nameof(ThemeSystemLabel));
		OnPropertyChanged(nameof(ThemeLightLabel));
		OnPropertyChanged(nameof(ThemeDarkLabel));
		NotifyChoicePropertiesChanged();
	}

	private async Task ApplyWidgetTintAsync(WidgetTintStrength tint)
	{
		_widgetAppearance.SetTint(tint);
		OnPropertyChanged(nameof(WidgetTintSubtleLabel));
		OnPropertyChanged(nameof(WidgetTintMediumLabel));
		OnPropertyChanged(nameof(WidgetTintStrongLabel));
		NotifyChoicePropertiesChanged();
		await _widgetRefresh.RefreshAsync();
	}

	private void NotifyChoicePropertiesChanged()
	{
		OnPropertyChanged(nameof(IsEnglishSelected));
		OnPropertyChanged(nameof(IsSpanishSelected));
		OnPropertyChanged(nameof(IsThemeSystemSelected));
		OnPropertyChanged(nameof(IsThemeLightSelected));
		OnPropertyChanged(nameof(IsThemeDarkSelected));
		OnPropertyChanged(nameof(IsWidgetTintSubtleSelected));
		OnPropertyChanged(nameof(IsWidgetTintMediumSelected));
		OnPropertyChanged(nameof(IsWidgetTintStrongSelected));
	}

	private void NotifyAccountPropertiesChanged()
	{
		OnPropertyChanged(nameof(IsGuest));
		OnPropertyChanged(nameof(IsSignedIn));
		OnPropertyChanged(nameof(SignedInEmail));
		OnPropertyChanged(nameof(CanRestoreCloudBackup));
		OnPropertyChanged(nameof(CanManageMcpTokens));
		OnPropertyChanged(nameof(ShowMcpTokenEmpty));
	}

	private void NotifyLocalizedPropertiesChanged()
	{
		OnPropertyChanged(nameof(Title));
		OnPropertyChanged(nameof(AccountSectionTitle));
		OnPropertyChanged(nameof(LanguageLabel));
		OnPropertyChanged(nameof(ThemeLabel));
		OnPropertyChanged(nameof(LanguageEnglishLabel));
		OnPropertyChanged(nameof(LanguageSpanishLabel));
		OnPropertyChanged(nameof(ThemeSystemLabel));
		OnPropertyChanged(nameof(ThemeLightLabel));
		OnPropertyChanged(nameof(ThemeDarkLabel));
		OnPropertyChanged(nameof(SignOutLabel));
		OnPropertyChanged(nameof(GoogleSignInLabel));
		OnPropertyChanged(nameof(GuestAccountDescription));
		OnPropertyChanged(nameof(SignedInAsLabel));
		OnPropertyChanged(nameof(AboutSectionTitle));
		OnPropertyChanged(nameof(AppVersionLabel));
		OnPropertyChanged(nameof(CreatedByLabel));
		OnPropertyChanged(nameof(ViewSourceLabel));
		OnPropertyChanged(nameof(LicenseLabel));
		OnPropertyChanged(nameof(CheckForUpdatesLabel));
		OnPropertyChanged(nameof(ExportDiagnosticLogsLabel));
		OnPropertyChanged(nameof(RestoreCloudBackupLabel));
		OnPropertyChanged(nameof(McpTokenSectionTitle));
		OnPropertyChanged(nameof(McpTokenHint));
		OnPropertyChanged(nameof(McpTokenCreateLabel));
		OnPropertyChanged(nameof(McpTokenCopyLabel));
		OnPropertyChanged(nameof(McpTokenHideLabel));
		OnPropertyChanged(nameof(McpTokenRevokeLabel));
		OnPropertyChanged(nameof(McpTokenEmptyLabel));
		OnPropertyChanged(nameof(WidgetSectionTitle));
		OnPropertyChanged(nameof(WidgetTintLabel));
		OnPropertyChanged(nameof(WidgetTintSubtleLabel));
		OnPropertyChanged(nameof(WidgetTintMediumLabel));
		OnPropertyChanged(nameof(WidgetTintStrongLabel));
		OnPropertyChanged(nameof(StartWithWindowsLabel));
		OnPropertyChanged(nameof(StartWithWindowsHint));
		if (!string.IsNullOrWhiteSpace(StartupErrorMessage))
		{
			StartupErrorMessage = _localization.Get("StartWithWindowsError");
		}

		if (IsSignedIn)
		{
			_ = RefreshMcpTokensAsync();
		}
	}
}
