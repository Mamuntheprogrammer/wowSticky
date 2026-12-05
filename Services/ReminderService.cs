using System.Windows.Threading;
using WowSticky.Models;

namespace WowSticky.Services;

/// <summary>
/// Sweeps due reminders on a background timer (never on the UI thread) and
/// advances the schedule before showing the popup, so a slow popup can never
/// cause the same reminder to fire twice.
/// </summary>
public sealed class ReminderService : IDisposable
{
    private readonly NoteService _noteService;
    private readonly Dispatcher _dispatcher;
    private readonly Timer _timer;
    private Action<Note>? _onReminder;
    private int _ticking;

    public ReminderService(NoteService noteService, Dispatcher dispatcher)
    {
        _noteService = noteService;
        _dispatcher = dispatcher;
        _timer = new Timer(OnTick, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start(Action<Note> onReminder)
    {
        _onReminder = onReminder;
        _timer.Change(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15));
    }

    public void Stop() => _timer.Change(Timeout.Infinite, Timeout.Infinite);

    private void OnTick(object? state)
    {
        // A slow disk or a busy pool should not pile up ticks.
        if (Interlocked.Exchange(ref _ticking, 1) == 1) return;
        try
        {
            var now = DateTime.Now;
            var notes = _noteService.GetReminders();

            foreach (var note in notes)
            {
                try
                {
                    if (string.IsNullOrEmpty(note.ReminderNextAt)) continue;
                    if (!DateTime.TryParse(note.ReminderNextAt, out var nextAt)) continue;
                    if (now < nextAt) continue;

                    var next = ComputeNextReminder(note.ReminderInterval, nextAt);
                    if (next is null)
                    {
                        _noteService.DisableReminder(note.Id);
                        note.ReminderEnabled = false;
                        note.ReminderNextAt = null;
                        note.ReminderInterval = "once";
                    }
                    else
                    {
                        _noteService.UpdateReminderNextAt(note.Id, next.Value.ToString("o"));
                        note.ReminderNextAt = next.Value.ToString("o");
                    }

                    _dispatcher.BeginInvoke(new Action(() => _onReminder?.Invoke(note)));
                }
                catch
                {
                    // One broken reminder row must not starve the others.
                }
            }
        }
        catch
        {
            // Database briefly busy: the next tick will retry.
        }
        finally
        {
            Interlocked.Exchange(ref _ticking, 0);
        }
    }

    /// <summary>Next occurrence strictly after <paramref name="now"/>.</summary>
    public static DateTime? ComputeNextReminder(string interval, DateTime from)
    {
        if (interval == "once") return null;

        var now = DateTime.Now;
        var next = from;
        var guard = 0;

        do
        {
            next = interval switch
            {
                "daily" => next.AddDays(1),
                "monthly" => next.AddMonths(1),
                "firstday" => new DateTime(next.Year, next.Month, 1).AddMonths(1).Date + from.TimeOfDay,
                "lastday" => new DateTime(next.Year, next.Month, 1).AddMonths(2).AddDays(-1).Date + from.TimeOfDay,
                _ => next.AddDays(1)
            };
        }
        while (next <= now && ++guard < 5000);

        return next > now ? next : null;
    }

    public void Dispose()
    {
        _timer.Dispose();
    }
}
