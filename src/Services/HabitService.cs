using OneTapHabits.Models;
using OneTapHabits.Services.Firebase;
using OneTapHabits.Services.Firestore;
using OneTapHabits.Services.Widget;

namespace OneTapHabits.Services;

public sealed class HabitService : IHabitService
{
	private readonly IAuthService _auth;
	private readonly IFirebaseAuthGateway _firebaseAuth;
	private readonly IFirestoreGateway _firestore;
	private readonly ILocalGuestStore _guestStore;
	private readonly ILocalCloudStore _cloudStore;

	public HabitService(
		IAuthService auth,
		IFirebaseAuthGateway firebaseAuth,
		IFirestoreGateway firestore,
		ILocalGuestStore guestStore,
		ILocalCloudStore cloudStore)
	{
		_auth = auth;
		_firebaseAuth = firebaseAuth;
		_firestore = firestore;
		_guestStore = guestStore;
		_cloudStore = cloudStore;
	}

	public async Task<IReadOnlyList<Habit>> GetActiveHabitsAsync()
	{
		if (_auth.IsGuest)
		{
			var guest = await _guestStore.LoadAsync();
			var habits = guest.Habits.Where(h => h.IsActive).ToList();
			var guestChanged = HabitSortOrderHelper.TryApplyLegacySortOrders(habits);
			guestChanged |= HabitEmojiMigrationHelper.TryMigrateLeadingEmojis(habits);
			if (guestChanged)
			{
				foreach (var habit in habits)
				{
					var stored = guest.Habits.First(h => h.Id == habit.Id);
					stored.SortOrder = habit.SortOrder;
					stored.Emoji = habit.Emoji;
					stored.Name = habit.Name;
				}

				await _guestStore.SaveAsync(guest);
			}

			return OrderHabits(habits);
		}

		var userId = RequireUserId();
		var cloudHabits = (await _cloudStore.GetActiveHabitsAsync(userId)).ToList();
		var cloudChanged = HabitSortOrderHelper.TryApplyLegacySortOrders(cloudHabits);
		cloudChanged |= HabitEmojiMigrationHelper.TryMigrateLeadingEmojis(cloudHabits);
		if (cloudChanged)
		{
			foreach (var habit in cloudHabits)
			{
				await _cloudStore.UpsertHabitAsync(userId, habit);
				QueueCloudHabitUpsert(habit);
			}
		}

		return OrderHabits(cloudHabits);
	}

	public async Task<Habit?> GetHabitAsync(string habitId)
	{
		if (_auth.IsGuest)
		{
			var guest = await _guestStore.LoadAsync();
			return guest.Habits.FirstOrDefault(h => h.Id == habitId);
		}

		return await _cloudStore.GetHabitAsync(RequireUserId(), habitId);
	}

	public async Task SaveHabitAsync(Habit habit)
	{
		var isNew = string.IsNullOrWhiteSpace(habit.Id);
		if (isNew)
		{
			habit.Id = Guid.NewGuid().ToString("N");
			habit.CreatedAt = DateTimeOffset.UtcNow;
			var existing = await GetActiveHabitsAsync();
			habit.SortOrder = HabitSortOrderHelper.GetNextSortOrder(existing);
		}

		habit.TimesPerDay = habit.ScheduleMode == HabitScheduleMode.SpecificDays
			? Math.Clamp(habit.TimesPerDay, 1, 10)
			: 1;
		habit.Emoji = NormalizeEmoji(habit.Emoji);
		habit.Description = NormalizeDescription(habit.Description);

		if (_auth.IsGuest)
		{
			var guest = await _guestStore.LoadAsync();
			guest.Habits.RemoveAll(h => h.Id == habit.Id);
			guest.Habits.Add(habit);
			await _guestStore.SaveAsync(guest);
		}
		else
		{
			await _cloudStore.UpsertHabitAsync(RequireUserId(), habit);
			QueueCloudHabitUpsert(habit);
		}
	}

	public async Task DeleteHabitAsync(string habitId)
	{
		var habit = await GetHabitAsync(habitId)
			?? throw new InvalidOperationException($"Habit not found: {habitId}");

		habit.IsActive = false;
		await SaveHabitAsync(habit);
	}

	public async Task<IReadOnlyList<Habit>> GetTodayHabitsAsync(DateOnly today)
	{
		var habits = await GetActiveHabitsAsync();
		return habits.Where(h => HabitScheduleHelper.IsVisibleOnDate(h, today)).ToList();
	}

	public async Task ReorderHabitsAsync(IReadOnlyList<string> orderedHabitIds)
	{
		if (orderedHabitIds.Count == 0)
		{
			return;
		}

		if (_auth.IsGuest)
		{
			var guest = await _guestStore.LoadAsync();
			var active = guest.Habits.Where(h => h.IsActive).ToList();
			ApplyReorder(active, orderedHabitIds);
			await _guestStore.SaveAsync(guest);
			return;
		}

		var userId = RequireUserId();
		var habits = (await GetActiveHabitsAsync()).ToList();
		ApplyReorder(habits, orderedHabitIds);
		foreach (var habit in habits)
		{
			await _cloudStore.UpsertHabitAsync(userId, habit);
			QueueCloudHabitUpsert(habit);
		}
	}

	private void QueueCloudHabitUpsert(Habit habit) =>
		_ = Task.Run(async () =>
		{
			try
			{
				await _firestore.SetDocumentAsync(
					$"{CloudHabitsCollectionPath()}/{habit.Id}",
					HabitFirestoreDto.FromModel(habit));
			}
			catch
			{
				// Local cache remains authoritative until next successful sync.
			}
		});

	private static void ApplyReorder(IList<Habit> habits, IReadOnlyList<string> orderedHabitIds)
	{
		for (var i = 0; i < orderedHabitIds.Count; i++)
		{
			var habit = habits.FirstOrDefault(h => h.Id == orderedHabitIds[i]);
			if (habit is not null)
			{
				habit.SortOrder = i;
			}
		}
	}

	private static IReadOnlyList<Habit> OrderHabits(IEnumerable<Habit> habits) =>
		habits.OrderBy(h => h.SortOrder).ThenBy(h => h.Name, StringComparer.OrdinalIgnoreCase).ToList();

	private static string NormalizeEmoji(string? emoji)
	{
		if (string.IsNullOrWhiteSpace(emoji))
		{
			return string.Empty;
		}

		var trimmed = emoji.Trim();
		return HabitNameDisplayHelper.IsSingleEmoji(trimmed) ? trimmed : string.Empty;
	}

	private static string NormalizeDescription(string? description)
	{
		if (string.IsNullOrWhiteSpace(description))
		{
			return string.Empty;
		}

		var trimmed = description.Trim();
		return trimmed.Length <= Habit.MaxDescriptionLength
			? trimmed
			: trimmed[..Habit.MaxDescriptionLength];
	}

	private string RequireUserId() =>
		_firebaseAuth.CurrentUser?.Uid
		?? throw new InvalidOperationException("User must be signed in.");

	private string CloudHabitsCollectionPath()
	{
		var userId = RequireUserId();
		return $"users/{userId}/habits";
	}
}
