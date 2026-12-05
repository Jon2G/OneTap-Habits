using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OneTapHabits.Models;
using OneTapHabits.Services;
using OneTapHabits.Services.Widget;
using System.Collections.ObjectModel;

namespace OneTapHabits.ViewModels;

public partial class HabitFormViewModel : ObservableObject, IQueryAttributable
{
	private static readonly int[] AllDays = [1, 2, 3, 4, 5, 6, 7];

	private static readonly string[] CommonEmojis =
	[
		"💪", "🏋️", "🏃", "🚴", "🧘", "🚶",
		"💊", "💧", "🥗", "🍎", "☕", "🚭",
		"📚", "✍️", "🧠", "🎯", "📝", "💻",
		"😴", "🧹", "🧼", "🦷", "🚿", "🧴",
		"🙏", "❤️", "😊", "🎧", "🎸", "🎨",
		"🌱", "🐕", "🐈", "💰", "⏰", "📵"
	];

	private readonly IHabitService _habitService;
	private readonly ILocalizationService _localization;
	private readonly IWidgetRefreshService _widgetRefresh;
	private readonly IHabitReminderService _reminderService;

	private string? _editingHabitId;

	[ObservableProperty]
	private string name = string.Empty;

	[ObservableProperty]
	private string emoji = string.Empty;

	[ObservableProperty]
	private string description = string.Empty;

	[ObservableProperty]
	private string selectedColorHex = HabitColorPalette.Default;

	[ObservableProperty]
	private string? errorMessage;

	[ObservableProperty]
	private bool showInWidget = true;

	[ObservableProperty]
	private bool isEveryDay = true;

	[ObservableProperty]
	private HabitScheduleMode scheduleMode = HabitScheduleMode.SpecificDays;

	[ObservableProperty]
	private int timesPerWeek = 3;

	[ObservableProperty]
	private int timesPerDay = 1;

	[ObservableProperty]
	private bool reminderEnabled;

	[ObservableProperty]
	private TimeSpan reminderTimeSpan = new(9, 0, 0);

	public bool IsEditing => !string.IsNullOrWhiteSpace(_editingHabitId);
	public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
	public bool ShowSpecificDaySelection => ScheduleMode == HabitScheduleMode.SpecificDays && !IsEveryDay;
	public bool ShowSpecificDaysSection => ScheduleMode == HabitScheduleMode.SpecificDays;
	public bool ShowTimesPerWeekSection => ScheduleMode == HabitScheduleMode.TimesPerWeek;
	public bool ShowTimesPerDaySection => ScheduleMode == HabitScheduleMode.SpecificDays;
	public bool ShowReminderTime => ReminderEnabled;
	public bool IsSpecificDaysMode => ScheduleMode == HabitScheduleMode.SpecificDays;
	public bool IsTimesPerWeekMode => ScheduleMode == HabitScheduleMode.TimesPerWeek;

	partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

	public ObservableCollection<DayToggleItem> WeekDays { get; } = [];
	public ObservableCollection<ColorSwatchItem> ColorOptions { get; } = [];
	public ObservableCollection<EmojiOptionItem> EmojiOptions { get; } = [];

	public HabitFormViewModel(
		IHabitService habitService,
		ILocalizationService localization,
		IWidgetRefreshService widgetRefresh,
		IHabitReminderService reminderService)
	{
		_habitService = habitService;
		_localization = localization;
		_widgetRefresh = widgetRefresh;
		_reminderService = reminderService;

		foreach (var hex in HabitColorPalette.All)
		{
			ColorOptions.Add(new ColorSwatchItem(hex));
		}

		foreach (var option in CommonEmojis)
		{
			EmojiOptions.Add(new EmojiOptionItem(option));
		}

		SelectedColorHex = HabitColorPalette.PickRandom();

		for (var day = 1; day <= 7; day++)
		{
			WeekDays.Add(new DayToggleItem(day, GetDayLabel(day), isSelected: true));
		}
	}

	public string Title => _localization.Get(IsEditing ? "EditHabit" : "AddHabit");
	public string HabitNameLabel => _localization.Get("HabitName");
	public string HabitNamePlaceholder => _localization.Get("HabitNamePlaceholder");
	public string HabitEmojiLabel => _localization.Get("HabitEmojiLabel");
	public string HabitEmojiClearLabel => _localization.Get("HabitEmojiClear");
	public string HabitDescriptionLabel => _localization.Get("HabitDescriptionLabel");
	public string HabitDescriptionPlaceholder => _localization.Get("HabitDescriptionPlaceholder");
	public int DescriptionMaxLength => Habit.MaxDescriptionLength;
	public string ColorLabel => _localization.Get("ColorLabel");
	public string ColorPreviewLabel => _localization.Get("ColorPreview");
	public string ColorPreviewHint => _localization.Get("ColorPreviewHint");
	public string ShowInWidgetLabel => _localization.Get("ShowInWidget");
	public string ScheduleLabel => _localization.Get("ScheduleLabel");
	public string ScheduleSpecificDaysLabel => _localization.Get("ScheduleSpecificDays");
	public string ScheduleTimesPerWeekLabel => _localization.Get("ScheduleTimesPerWeek");
	public string TargetDaysLabel => _localization.Get("TargetDays");
	public string EveryDayLabel => _localization.Get("EveryDay");
	public string TimesPerWeekHint => _localization.Get("TimesPerWeekHint");
	public string TimesPerWeekDisplay => string.Format(_localization.Get("TimesPerWeekFormat"), TimesPerWeek);
	public string TimesPerDayHint => _localization.Get("TimesPerDayHint");
	public string TimesPerDayDisplay => string.Format(_localization.Get("TimesPerDayFormat"), TimesPerDay);
	public string ReminderLabel => _localization.Get("ReminderLabel");
	public string ReminderHint => _localization.Get("ReminderHint");

	public double TimesPerWeekStepper
	{
		get => TimesPerWeek;
		set => TimesPerWeek = (int)Math.Clamp(Math.Round(value), 1, 6);
	}

	public double TimesPerDayStepper
	{
		get => TimesPerDay;
		set => TimesPerDay = (int)Math.Clamp(Math.Round(value), 1, 10);
	}

	public string SaveLabel => _localization.Get("Save");

	public string PreviewName
	{
		get
		{
			var title = HabitNameDisplayHelper.GetCardTitle(Emoji, Name, Description);
			return string.IsNullOrWhiteSpace(title) ? HabitNamePlaceholder : title;
		}
	}
	public string PreviewEmoji => Emoji?.Trim() ?? string.Empty;
	public bool HasPreviewEmoji => !string.IsNullOrWhiteSpace(PreviewEmoji);
	public string PreviewDescription => HabitNameDisplayHelper.GetCardDescription(Emoji, Name, Description);
	public bool HasPreviewDescription => !string.IsNullOrWhiteSpace(PreviewDescription);
	public bool ShowColorPreviewHint => !HasPreviewDescription;
	public Color PreviewAccentColor => Color.FromArgb(SelectedColorHex);

	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (query.TryGetValue("habitId", out var value) && value is string habitId && !string.IsNullOrWhiteSpace(habitId))
		{
			_ = LoadForEditAsync(habitId);
			return;
		}

		_editingHabitId = null;
		OnPropertyChanged(nameof(IsEditing));
		OnPropertyChanged(nameof(Title));
	}

	partial void OnNameChanged(string value)
	{
		OnPropertyChanged(nameof(PreviewName));
		OnPropertyChanged(nameof(PreviewDescription));
		OnPropertyChanged(nameof(HasPreviewDescription));
		OnPropertyChanged(nameof(ShowColorPreviewHint));
	}

	partial void OnEmojiChanged(string value)
	{
		SyncEmojiSelection();
		OnPropertyChanged(nameof(PreviewEmoji));
		OnPropertyChanged(nameof(HasPreviewEmoji));
		OnPropertyChanged(nameof(PreviewName));
		OnPropertyChanged(nameof(PreviewDescription));
		OnPropertyChanged(nameof(HasPreviewDescription));
		OnPropertyChanged(nameof(ShowColorPreviewHint));
	}

	partial void OnDescriptionChanged(string value)
	{
		OnPropertyChanged(nameof(PreviewName));
		OnPropertyChanged(nameof(PreviewDescription));
		OnPropertyChanged(nameof(HasPreviewDescription));
		OnPropertyChanged(nameof(ShowColorPreviewHint));
	}

	partial void OnTimesPerWeekChanged(int value)
	{
		OnPropertyChanged(nameof(TimesPerWeekDisplay));
		OnPropertyChanged(nameof(TimesPerWeekStepper));
	}

	partial void OnTimesPerDayChanged(int value)
	{
		OnPropertyChanged(nameof(TimesPerDayDisplay));
		OnPropertyChanged(nameof(TimesPerDayStepper));
	}

	partial void OnReminderEnabledChanged(bool value) => OnPropertyChanged(nameof(ShowReminderTime));

	partial void OnScheduleModeChanged(HabitScheduleMode value)
	{
		OnPropertyChanged(nameof(ShowSpecificDaySelection));
		OnPropertyChanged(nameof(ShowSpecificDaysSection));
		OnPropertyChanged(nameof(ShowTimesPerWeekSection));
		OnPropertyChanged(nameof(ShowTimesPerDaySection));
		OnPropertyChanged(nameof(IsSpecificDaysMode));
		OnPropertyChanged(nameof(IsTimesPerWeekMode));
	}

	partial void OnIsEveryDayChanged(bool value)
	{
		OnPropertyChanged(nameof(ShowSpecificDaySelection));
		if (value)
		{
			foreach (var day in WeekDays)
			{
				day.IsSelected = true;
			}
		}
	}

	partial void OnSelectedColorHexChanged(string value)
	{
		SyncColorSelection();
		OnPropertyChanged(nameof(PreviewAccentColor));
	}

	[RelayCommand]
	private void SelectColor(ColorSwatchItem swatch)
	{
		SelectedColorHex = swatch.Hex;
	}

	[RelayCommand]
	private void SelectEmoji(EmojiOptionItem option)
	{
		Emoji = option.Emoji;
	}

	[RelayCommand]
	private void ClearEmoji()
	{
		Emoji = string.Empty;
	}

	[RelayCommand]
	private void SetScheduleSpecificDays()
	{
		ScheduleMode = HabitScheduleMode.SpecificDays;
	}

	[RelayCommand]
	private void SetScheduleTimesPerWeek()
	{
		ScheduleMode = HabitScheduleMode.TimesPerWeek;
	}

	[RelayCommand]
	private async Task SaveAsync()
	{
		ErrorMessage = null;

		if (string.IsNullOrWhiteSpace(Name))
		{
			ErrorMessage = _localization.Get("ErrorHabitNameRequired");
			return;
		}

		var normalizedEmoji = Emoji?.Trim() ?? string.Empty;
		if (!string.IsNullOrEmpty(normalizedEmoji) && !HabitNameDisplayHelper.IsSingleEmoji(normalizedEmoji))
		{
			ErrorMessage = _localization.Get("ErrorInvalidEmoji");
			return;
		}

		var normalizedDescription = (Description ?? string.Empty).Trim();
		if (normalizedDescription.Length > Habit.MaxDescriptionLength)
		{
			normalizedDescription = normalizedDescription[..Habit.MaxDescriptionLength];
		}

		List<int> targetDays;
		var mode = ScheduleMode;
		var weeklyTarget = TimesPerWeek;

		if (mode == HabitScheduleMode.TimesPerWeek)
		{
			if (weeklyTarget is < 1 or > 6)
			{
				ErrorMessage = _localization.Get("ErrorTimesPerWeekRequired");
				return;
			}

			targetDays = [1, 2, 3, 4, 5, 6, 7];
		}
		else
		{
			targetDays = IsEveryDay
				? [1, 2, 3, 4, 5, 6, 7]
				: WeekDays.Where(d => d.IsSelected).Select(d => d.Day).ToList();

			if (targetDays.Count == 0)
			{
				ErrorMessage = _localization.Get("ErrorTargetDayRequired");
				return;
			}
		}

		try
		{
			Habit habit;
			if (IsEditing)
			{
				habit = await _habitService.GetHabitAsync(_editingHabitId!)
					?? throw new InvalidOperationException(_localization.Get("ErrorHabitNotFound"));
			}
			else
			{
				habit = new Habit();
			}

			habit.Name = Name.Trim();
			habit.Emoji = normalizedEmoji;
			habit.Description = normalizedDescription;
			habit.ColorHex = HabitColorPalette.Normalize(SelectedColorHex);
			habit.ShowInWidget = ShowInWidget;
			habit.TargetDays = targetDays;
			habit.ScheduleMode = mode;
			habit.TimesPerWeek = mode == HabitScheduleMode.TimesPerWeek ? weeklyTarget : 1;
			habit.TimesPerDay = mode == HabitScheduleMode.SpecificDays ? TimesPerDay : 1;
			habit.ReminderEnabled = ReminderEnabled;
			habit.ReminderTime = ReminderEnabled ? TimeOnly.FromTimeSpan(ReminderTimeSpan) : null;

			await _habitService.SaveHabitAsync(habit);
			if (ReminderEnabled)
			{
				await _reminderService.RequestPermissionIfNeededAsync();
			}

			await _reminderService.ScheduleAsync(habit);
			await _widgetRefresh.RefreshAsync();
			await Shell.Current.GoToAsync("..");
		}
		catch (Exception ex)
		{
			ErrorMessage = UserFriendlyErrorMapper.FromException(ex, _localization);
		}
	}

	private async Task LoadForEditAsync(string habitId)
	{
		ErrorMessage = null;
		_editingHabitId = habitId;
		OnPropertyChanged(nameof(IsEditing));
		OnPropertyChanged(nameof(Title));

		var habit = await _habitService.GetHabitAsync(habitId);
		if (habit is null)
		{
			ErrorMessage = _localization.Get("ErrorHabitNotFound");
			await Shell.Current.GoToAsync("..");
			return;
		}

		Name = habit.Name;
		Emoji = habit.Emoji ?? string.Empty;
		Description = habit.Description ?? string.Empty;
		SelectedColorHex = HabitColorPalette.Normalize(habit.ColorHex);
		ShowInWidget = habit.ShowInWidget;
		ScheduleMode = habit.ScheduleMode;
		TimesPerWeek = habit.TimesPerWeek;
		TimesPerDay = habit.TimesPerDay;
		ReminderEnabled = habit.ReminderEnabled;
		ReminderTimeSpan = habit.ReminderTime?.ToTimeSpan() ?? new TimeSpan(9, 0, 0);

		if (habit.ScheduleMode == HabitScheduleMode.SpecificDays)
		{
			var selectedDays = habit.TargetDays.ToHashSet();
			IsEveryDay = AllDays.All(selectedDays.Contains);
			foreach (var day in WeekDays)
			{
				day.IsSelected = selectedDays.Contains(day.Day);
			}
		}
		else
		{
			IsEveryDay = true;
			foreach (var day in WeekDays)
			{
				day.IsSelected = true;
			}
		}

		SyncColorSelection();
		SyncEmojiSelection();
		OnPropertyChanged(nameof(ShowSpecificDaySelection));
		OnPropertyChanged(nameof(ShowSpecificDaysSection));
		OnPropertyChanged(nameof(ShowTimesPerWeekSection));
		OnPropertyChanged(nameof(ShowTimesPerDaySection));
		OnPropertyChanged(nameof(ShowReminderTime));
		OnPropertyChanged(nameof(IsSpecificDaysMode));
		OnPropertyChanged(nameof(IsTimesPerWeekMode));
		OnPropertyChanged(nameof(TimesPerWeekDisplay));
		OnPropertyChanged(nameof(TimesPerWeekStepper));
		OnPropertyChanged(nameof(TimesPerDayDisplay));
		OnPropertyChanged(nameof(TimesPerDayStepper));
		OnPropertyChanged(nameof(PreviewName));
		OnPropertyChanged(nameof(PreviewEmoji));
		OnPropertyChanged(nameof(HasPreviewEmoji));
		OnPropertyChanged(nameof(PreviewDescription));
		OnPropertyChanged(nameof(HasPreviewDescription));
		OnPropertyChanged(nameof(ShowColorPreviewHint));
		OnPropertyChanged(nameof(PreviewAccentColor));
	}

	private void SyncColorSelection()
	{
		foreach (var option in ColorOptions)
		{
			option.IsSelected = option.Hex.Equals(SelectedColorHex, StringComparison.OrdinalIgnoreCase);
		}
	}

	private void SyncEmojiSelection()
	{
		foreach (var option in EmojiOptions)
		{
			option.IsSelected = option.Emoji == Emoji;
		}
	}

	private string GetDayLabel(int day) => day switch
	{
		1 => _localization.Get("DayMon"),
		2 => _localization.Get("DayTue"),
		3 => _localization.Get("DayWed"),
		4 => _localization.Get("DayThu"),
		5 => _localization.Get("DayFri"),
		6 => _localization.Get("DaySat"),
		7 => _localization.Get("DaySun"),
		_ => day.ToString()
	};
}

public partial class ColorSwatchItem : ObservableObject
{
	public ColorSwatchItem(string hex) => Hex = hex;

	public string Hex { get; }

	public Color DisplayColor => Color.FromArgb(Hex);

	[ObservableProperty]
	private bool isSelected;
}

public partial class EmojiOptionItem : ObservableObject
{
	public EmojiOptionItem(string emoji) => Emoji = emoji;

	public string Emoji { get; }

	[ObservableProperty]
	private bool isSelected;
}

public partial class DayToggleItem(int day, string label, bool isSelected) : ObservableObject
{
	public int Day { get; } = day;
	public string Label { get; } = label;

	[ObservableProperty]
	private bool isSelected = isSelected;
}
