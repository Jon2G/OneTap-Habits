using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using OneTapHabits.Services;
using OneTapHabits.Services.Firebase;
using OneTapHabits.Services.Widget;
using OneTapHabits.ViewModels;
using OneTapHabits.Views;

#if ANDROID
using Plugin.Firebase.Auth;
using Plugin.Firebase.Crashlytics;
using Plugin.Firebase.Core.Platforms.Android;
using Plugin.Firebase.Firestore;
using Plugin.LocalNotification;
#elif IOS
using Plugin.Firebase.Auth;
using Plugin.Firebase.Core.Platforms.iOS;
using Plugin.Firebase.Firestore;
#elif WINDOWS
using OneTapHabits.Platforms.Windows.Services;
#endif

namespace OneTapHabits;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
#if ANDROID
			.UseLocalNotification()
#endif
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				fonts.AddFont("MaterialIcons-Regular.ttf", "MaterialIcons");
			})
			.RegisterFirebaseServices();

		builder.Services.AddSingleton<DiagnosticLogBuffer>();
		builder.Services.AddSingleton<IDiagnosticLogService, DiagnosticLogService>();
		builder.Services.AddSingleton<IAuthService, AuthService>();
		builder.Services.AddSingleton<ILocalGuestStore, LocalGuestStore>();
		builder.Services.AddSingleton<ILocalCloudStore, LocalCloudStore>();
		builder.Services.AddSingleton<ICloudSyncService, CloudSyncService>();
		builder.Services.AddSingleton<ILocalCloudStoreMigrationService, LocalCloudStoreMigrationService>();
		builder.Services.AddSingleton<ICloudRestoreService, CloudRestoreService>();
		builder.Services.AddSingleton<IMcpTokenService, McpTokenService>();
		builder.Services.AddSingleton<IGuestDataSyncService, GuestDataSyncService>();
		builder.Services.AddSingleton<IFirstLaunchSeedService, FirstLaunchSeedService>();
		builder.Services.AddSingleton<IHabitService, HabitService>();
		builder.Services.AddSingleton<ILogService, LogService>();
		builder.Services.AddSingleton<IStreakService, StreakService>();
		builder.Services.AddSingleton<IWeeklyProgressService, WeeklyProgressService>();
		builder.Services.AddSingleton<ILocalizationService, LocalizationService>();
		builder.Services.AddSingleton<IThemeService, ThemeService>();
		builder.Services.AddSingleton<IWidgetAppearanceService, WidgetAppearanceService>();
		builder.Services.AddSingleton<UpdateService>();
		builder.Services.AddSingleton<UpdateCoordinator>();

#if ANDROID
		builder.Services.AddSingleton<IWidgetRefreshService, Platforms.Android.Services.WidgetRefreshService>();
		builder.Services.AddSingleton<IGoogleSignInService, Platforms.Android.Services.AndroidGoogleSignInService>();
		builder.Services.AddSingleton<IHabitReminderService, Platforms.Android.Services.AndroidHabitReminderService>();
		builder.Services.AddSingleton<IAppStartupService, NoOpAppStartupService>();
#elif WINDOWS
		builder.Services.AddSingleton<WindowsFirebaseAuthGateway>();
		builder.Services.AddSingleton<IFirebaseAuthGateway>(sp => sp.GetRequiredService<WindowsFirebaseAuthGateway>());
		builder.Services.AddSingleton<IFirestoreGateway, WindowsFirestoreGateway>();
		builder.Services.AddSingleton<IWidgetRefreshService, Platforms.Windows.Services.WindowsWidgetRefreshService>();
		builder.Services.AddSingleton<IGoogleSignInService, WindowsGoogleSignInService>();
		builder.Services.AddSingleton<IHabitReminderService, NoOpHabitReminderService>();
		builder.Services.AddSingleton<IAppStartupService, Platforms.Windows.Services.WindowsAppStartupService>();
#else
		builder.Services.AddSingleton<IWidgetRefreshService, NoOpWidgetRefreshService>();
		builder.Services.AddSingleton<IGoogleSignInService, NoOpGoogleSignInService>();
		builder.Services.AddSingleton<IHabitReminderService, NoOpHabitReminderService>();
		builder.Services.AddSingleton<IAppStartupService, NoOpAppStartupService>();
#endif

		builder.Services.AddTransient<TodayViewModel>();
		builder.Services.AddTransient<CalendarViewModel>();
		builder.Services.AddTransient<HabitFormViewModel>();
		builder.Services.AddTransient<SettingsViewModel>();

		builder.Services.AddTransient<TodayPage>();
		builder.Services.AddTransient<CalendarPage>();
		builder.Services.AddTransient<HabitFormPage>();
		builder.Services.AddTransient<SettingsPage>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}

	private static MauiAppBuilder RegisterFirebaseServices(this MauiAppBuilder builder)
	{
		builder.ConfigureLifecycleEvents(events =>
		{
#if ANDROID
			events.AddAndroid(android => android.OnCreate((activity, _) =>
			{
				CrossFirebase.Initialize(activity, () => Platform.CurrentActivity);
				CrossFirebaseCrashlytics.Current.SetCrashlyticsCollectionEnabled(true);
				ScheduleRemindersOnStartup();
				return;
			}));
#elif IOS
			events.AddiOS(iOS => iOS.WillFinishLaunching((_, _) =>
			{
				CrossFirebase.Initialize();
				return false;
			}));
#endif
		});

#if ANDROID || IOS
		builder.Services.AddSingleton(_ => CrossFirebaseAuth.Current);
		builder.Services.AddSingleton(_ => CrossFirebaseFirestore.Current);
		builder.Services.AddSingleton<IFirebaseAuthGateway, PluginFirebaseAuthGateway>();
		builder.Services.AddSingleton<IFirestoreGateway, PluginFirestoreGateway>();
#endif

		return builder;
	}

	private static void ScheduleRemindersOnStartup()
	{
		_ = Task.Run(async () =>
		{
			try
			{
				await Task.Delay(500);
				var reminderService = IPlatformApplication.Current?.Services.GetService<IHabitReminderService>();
				if (reminderService is not null)
				{
					await reminderService.RescheduleAllAsync();
				}
			}
			catch
			{
				// Non-fatal if reminders fail to schedule at startup.
			}
		});
	}
}
