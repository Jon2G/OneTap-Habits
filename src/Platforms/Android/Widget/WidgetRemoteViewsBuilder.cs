using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;
using OneTapHabits.Models;
using OneTapHabits.Platforms.Android.Services;
using OneTapHabits.Services.Widget;
using OneTapHabits.Widget;

namespace OneTapHabits.Platforms.Android.AppWidgets;

public static class WidgetRemoteViewsBuilder
{
	private const string Tag = "OneTapWidget";

	private static readonly int[] CellIds =
	[
		Resource.Id.cell0, Resource.Id.cell1, Resource.Id.cell2,
		Resource.Id.cell3, Resource.Id.cell4, Resource.Id.cell5
	];

	private static readonly int[] NameIds =
	[
		Resource.Id.cell0_name, Resource.Id.cell1_name, Resource.Id.cell2_name,
		Resource.Id.cell3_name, Resource.Id.cell4_name, Resource.Id.cell5_name
	];

	private static readonly int[] ProgressIds =
	[
		Resource.Id.cell0_progress, Resource.Id.cell1_progress, Resource.Id.cell2_progress,
		Resource.Id.cell3_progress, Resource.Id.cell4_progress, Resource.Id.cell5_progress
	];

	public static RemoteViews Build(Context context, WidgetSnapshot snapshot, WidgetTapAnimation? tapAnimation = null)
	{
		var views = new RemoteViews(context.PackageName!, Resource.Layout.widget_habits);

		if (!snapshot.IsSignedIn)
		{
			ShowOpenAppEmpty(views, context);
			AttachOpenAppClick(views, context);
			return views;
		}

		if (snapshot.Habits.Count == 0)
		{
			var message = snapshot.OverflowCount > 0
				? context.GetString(Resource.String.widget_overflow, snapshot.OverflowCount)!
				: context.GetString(Resource.String.widget_all_done)!;
			ShowEmpty(views, message);
			AttachOpenAppClick(views, context);
			return views;
		}

		views.SetViewVisibility(Resource.Id.empty_container, ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.grid_container, ViewStates.Visible);

		var layout = OneTapHabits.Services.Widget.WidgetGridLayoutHelper.GetLayout(snapshot.Habits.Count);
		views.SetViewVisibility(Resource.Id.row0, layout.ShowRow0 ? ViewStates.Visible : ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.row1, layout.ShowRow1 ? ViewStates.Visible : ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.row2, layout.ShowRow2 ? ViewStates.Visible : ViewStates.Gone);

		for (var i = 0; i < CellIds.Length; i++)
		{
			if (!layout.VisibleCells[i])
			{
				views.SetViewVisibility(CellIds[i], ViewStates.Gone);
				continue;
			}

			var habit = snapshot.Habits[i];
			views.SetViewVisibility(CellIds[i], ViewStates.Visible);
			var displayText = HabitNameDisplayHelper.GetWidgetDisplayText(habit.Emoji, habit.Name);
			views.SetTextViewText(NameIds[i], displayText);
			var progressText = WidgetProgressFormatter.FormatProgress(habit.Count, habit.TimesPerDay);
			if (progressText is null)
			{
				views.SetViewVisibility(ProgressIds[i], ViewStates.Gone);
			}
			else
			{
				views.SetViewVisibility(ProgressIds[i], ViewStates.Visible);
				views.SetTextViewText(ProgressIds[i], progressText);
			}
			if (HabitNameDisplayHelper.ShouldUseLargeWidgetText(habit.Emoji, habit.Name))
			{
				views.SetTextViewTextSize(
					NameIds[i],
					(int)ComplexUnitType.Sp,
					HabitNameDisplayHelper.WidgetSingleEmojiTextSizeSp);
				views.SetInt(NameIds[i], "setMaxLines", 1);
			}

			var tintPercent = Preferences.Default.Get(
				WidgetAppearanceHelper.TintPreferenceKey,
				WidgetAppearanceHelper.DefaultTintPercent);
			var cellBgHex = WidgetAppearanceHelper.BlendCellBackground(habit.ColorHex, tintPercent);
			views.SetInt(CellIds[i], "setBackgroundColor", ParseColor(cellBgHex));

			if (tapAnimation is not null && tapAnimation.CellIndex == i)
			{
				ApplyTapAnimation(views, context, i, tapAnimation.Kind);
			}

			views.SetOnClickPendingIntent(CellIds[i], CreateCompleteIntent(context, habit.Id, i));
			if (progressText is not null && habit.Count > 0)
			{
				views.SetOnClickPendingIntent(ProgressIds[i], CreateDecrementIntent(context, habit.Id, i + 200));
			}
		}

		if (snapshot.OverflowCount > 0)
		{
			views.SetViewVisibility(Resource.Id.overflow_label, ViewStates.Visible);
			views.SetTextViewText(
				Resource.Id.overflow_label,
				context.GetString(Resource.String.widget_overflow, snapshot.OverflowCount)!);
			AttachOpenAppClick(views, context, Resource.Id.overflow_label);
		}
		else
		{
			views.SetViewVisibility(Resource.Id.overflow_label, ViewStates.Gone);
		}

		return views;
	}

	public static void UpdateSignInFallback(Context context, AppWidgetManager appWidgetManager, int widgetId)
	{
		try
		{
			var views = new RemoteViews(context.PackageName!, Resource.Layout.widget_habits);
			ShowOpenAppEmpty(views, context);
			AttachOpenAppClick(views, context);
			appWidgetManager.UpdateAppWidget(widgetId, views);
		}
		catch (Exception ex)
		{
			Log.Error(Tag, $"Fallback widget update failed for widget {widgetId}: {ex}");
		}
	}

	private static void ApplyTapAnimation(
		RemoteViews views,
		Context context,
		int cellIndex,
		WidgetTapAnimationKind kind)
	{
		if (cellIndex < 0 || cellIndex >= CellIds.Length)
		{
			return;
		}

		var feedbackText = kind switch
		{
			WidgetTapAnimationKind.Complete => context.GetString(Resource.String.widget_tap_complete)!,
			WidgetTapAnimationKind.PlusOne => context.GetString(Resource.String.widget_tap_plus_one)!,
			WidgetTapAnimationKind.MinusOne => context.GetString(Resource.String.widget_tap_minus_one)!,
			_ => "+1"
		};

		var textSizeSp = kind switch
		{
			WidgetTapAnimationKind.Complete => 26f,
			WidgetTapAnimationKind.MinusOne => 22f,
			_ => 22f
		};
		views.SetTextViewText(NameIds[cellIndex], feedbackText);
		views.SetTextViewTextSize(NameIds[cellIndex], (int)ComplexUnitType.Sp, textSizeSp);
		views.SetTextColor(NameIds[cellIndex], global::Android.Graphics.Color.ParseColor(CompleteGreenHex));
		views.SetInt(NameIds[cellIndex], "setMaxLines", 1);
		views.SetViewVisibility(ProgressIds[cellIndex], ViewStates.Gone);
		views.SetInt(CellIds[cellIndex], "setBackgroundColor", ParseColor(CompleteCellBackgroundHex));
	}

	private const string CompleteGreenHex = "#22C55E";
	private const string CompleteCellBackgroundHex = "#1A3D2E";

	private static void ShowOpenAppEmpty(RemoteViews views, Context context)
	{
		views.SetViewVisibility(Resource.Id.grid_container, ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.overflow_label, ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.empty_container, ViewStates.Visible);
		views.SetTextViewText(Resource.Id.empty_message, context.GetString(Resource.String.widget_open_app)!);
		views.SetTextViewText(Resource.Id.empty_hint, context.GetString(Resource.String.widget_open_app_hint)!);
		views.SetViewVisibility(Resource.Id.empty_hint, ViewStates.Visible);
	}

	private static void ShowEmpty(RemoteViews views, string message)
	{
		views.SetViewVisibility(Resource.Id.grid_container, ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.overflow_label, ViewStates.Gone);
		views.SetViewVisibility(Resource.Id.empty_container, ViewStates.Visible);
		views.SetTextViewText(Resource.Id.empty_message, message);
		views.SetViewVisibility(Resource.Id.empty_hint, ViewStates.Gone);
	}

	private static void AttachOpenAppClick(RemoteViews views, Context context, int? extraViewId = null)
	{
		var openApp = CreateOpenAppIntent(context);
		if (openApp is null)
		{
			return;
		}

		views.SetOnClickPendingIntent(Resource.Id.empty_container, openApp);
		views.SetOnClickPendingIntent(Resource.Id.widget_root, openApp);
		if (extraViewId is int viewId)
		{
			views.SetOnClickPendingIntent(viewId, openApp);
		}
	}

	private static PendingIntent? CreateCompleteIntent(Context context, string habitId, int requestCode)
	{
		var intent = new Intent(WidgetConstants.ActionCompleteHabit);
		intent.SetComponent(new ComponentName(context, WidgetConstants.PackageName + ".AppWidgets.WidgetTapReceiver"));
		intent.PutExtra(WidgetConstants.ExtraHabitId, habitId);
		intent.SetData(global::Android.Net.Uri.Parse($"onetaphabits://habit/{habitId}"));

		var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
		return PendingIntent.GetBroadcast(context, requestCode + 100, intent, flags);
	}

	private static PendingIntent? CreateDecrementIntent(Context context, string habitId, int requestCode)
	{
		var intent = new Intent(WidgetConstants.ActionCompleteHabit);
		intent.SetComponent(new ComponentName(context, WidgetConstants.PackageName + ".AppWidgets.WidgetTapReceiver"));
		intent.PutExtra(WidgetConstants.ExtraHabitId, habitId);
		intent.SetData(global::Android.Net.Uri.Parse($"onetaphabits://habit/{habitId}/decrement"));

		var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
		return PendingIntent.GetBroadcast(context, requestCode + 300, intent, flags);
	}

	private static PendingIntent? CreateOpenAppIntent(Context context)
	{
		var intent = new Intent(context, typeof(MainActivity));
		intent.SetAction(WidgetConstants.ActionOpenApp);
		intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop);

		var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
		return PendingIntent.GetActivity(context, 0, intent, flags);
	}

	private static int ParseColor(string colorHex)
	{
		try
		{
			return global::Android.Graphics.Color.ParseColor(colorHex).ToArgb();
		}
		catch
		{
			return global::Android.Graphics.Color.ParseColor(WidgetAppearanceHelper.BaseCellColorHex).ToArgb();
		}
	}
}
