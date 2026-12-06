using System.Diagnostics;
using Microsoft.Data.Sqlite;
using WowSticky.Models;

namespace WowSticky.Services;

/// <summary>
/// Headless check of the storage layer. Run with: WowSticky.exe --selftest
/// A log is written to %LOCALAPPDATA%\WowSticky\selftest.log and the process
/// exit code is 0 on success, 1 on failure.
/// </summary>
public static class SelfTest
{
    public static bool Run()
    {
        var lines = new List<string>();
        var tempDir = Path.Combine(Path.GetTempPath(), "WowStickySelfTest-" + Guid.NewGuid().ToString("N"));
        var passed = false;

        try
        {
            Directory.CreateDirectory(tempDir);
            var dbPath = Path.Combine(tempDir, "test.db");
            var db = new DatabaseService(dbPath);
            var folders = new FolderService(db);
            var notes = new NoteService(db);

            // Folders are case-insensitive like Windows itself.
            var folder = folders.GetOrCreate(@"C:\WowStickyTest");
            Check(folder.Id.Length > 0, "folder created", lines);
            Check(folders.GetByPath(@"c:\wowstickytest")?.Id == folder.Id,
                "folder path is case-insensitive", lines);

            // Note CRUD.
            var note = notes.Create(folder.Id, 100, 120);
            Check(note.Color == "#F5F0E8" && note.TextColor == "#000000",
                "new notes default to off-white with black text", lines);
            notes.Update(note.Id, "Groceries", "milk\neggs", "#8CE99A", 16, "#1864AB");
            notes.UpdateBounds(note.Id, 140, 160, 360, 400);
            notes.SetAlwaysOnTop(note.Id, false);

            var loaded = notes.GetById(note.Id);
            Check(loaded != null, "note loads", lines);
            Check(loaded!.Title == "Groceries" && loaded.Content.Contains("eggs"), "note text saved", lines);
            Check(loaded.Color == "#8CE99A" && loaded.FontSize == 16, "note color and font saved", lines);
            Check(loaded.TextColor == "#1864AB", "text color saved", lines);
            Check(Math.Abs(loaded.XPosition - 140) < 0.01 && Math.Abs(loaded.Width - 360) < 0.01,
                "note bounds saved", lines);
            Check(!loaded.AlwaysOnTop, "always-on-top saved", lines);

            // Search across titles and bodies.
            var search = notes.Search("eggs");
            Check(search.Count == 1 && search[0].Note.Id == note.Id, "search finds body text", lines);
            Check(search[0].FolderName.EndsWith("WowStickyTest", StringComparison.OrdinalIgnoreCase),
                "search returns folder name", lines);

            // Duplicate.
            var copy = notes.Duplicate(note.Id);
            Check(notes.GetById(copy.Id) != null, "duplicate exists", lines);
            Check(copy.Title.EndsWith("(Copy)"), "duplicate is named as a copy", lines);
            Check(copy.Color == "#8CE99A" && copy.TextColor == "#1864AB",
                "duplicate keeps colors", lines);
            notes.DeletePermanently(copy.Id);

            // Reminders.
            var at = DateTime.Now.AddMinutes(10);
            notes.UpdateReminder(note.Id, true, at.ToString("o"), "daily");
            Check(notes.GetReminders().Any(n => n.Id == note.Id), "reminder is listed", lines);
            notes.SnoozeReminder(note.Id, at.AddMinutes(5));
            Check(notes.GetById(note.Id)!.ReminderEnabled, "snooze keeps the reminder enabled", lines);
            notes.DisableReminder(note.Id);
            Check(!notes.GetById(note.Id)!.ReminderEnabled, "reminder can be removed", lines);

            var nextDaily = ReminderService.ComputeNextReminder("daily", DateTime.Now.AddDays(-1));
            Check(nextDaily.HasValue && nextDaily.Value > DateTime.Now, "daily reminder advances", lines);
            Check(ReminderService.ComputeNextReminder("once", DateTime.Now) == null,
                "one-time reminder has no next run", lines);

            // Trash, restore, empty.
            notes.Trash(note.Id);
            Check(notes.GetByFolder(folder.Id).All(n => n.Id != note.Id), "trashed note leaves the folder", lines);
            Check(notes.GetTrashCount() == 1, "trash count is correct", lines);
            Check(notes.GetTrashedWithFolders().Any(n => n.Note.Id == note.Id), "trash lists the note", lines);
            notes.Restore(note.Id);
            Check(notes.GetTrashCount() == 0, "restore clears the trash", lines);
            Check(notes.GetByFolder(folder.Id).Any(n => n.Id == note.Id), "restored note returns", lines);

            notes.Trash(note.Id);
            notes.EmptyTrash();
            Check(notes.GetTrashCount() == 0 && notes.GetById(note.Id) == null, "empty trash deletes", lines);

            // Bulk timing: 200 notes, then a folder load and a search.
            var bulk = folders.GetOrCreate(@"C:\WowStickyBulk");
            var bulkWatch = Stopwatch.StartNew();
            for (var i = 0; i < 200; i++)
            {
                var n = notes.Create(bulk.Id, 50 + i % 10, 50 + i % 10);
                notes.Update(n.Id, $"Bulk {i}", $"payload {i} shared-token");
            }
            bulkWatch.Stop();

            var loadWatch = Stopwatch.StartNew();
            var bulkNotes = notes.GetByFolder(bulk.Id);
            loadWatch.Stop();

            var searchWatch = Stopwatch.StartNew();
            var bulkSearch = notes.Search("shared-token", limit: 300);
            searchWatch.Stop();

            Check(bulkNotes.Count == 200, "bulk folder loads 200 notes", lines);
            Check(bulkSearch.Count == 200, "bulk search finds 200 notes", lines);

            lines.Add($"perf: 200 inserts+updates {bulkWatch.ElapsedMilliseconds} ms, " +
                      $"folder load {loadWatch.ElapsedMilliseconds} ms, search {searchWatch.ElapsedMilliseconds} ms");

            passed = true;
            lines.Add("SELFTEST PASS");
        }
        catch (Exception ex)
        {
            lines.Add("SELFTEST FAIL: " + ex);
        }
        finally
        {
            try
            {
                SqliteConnection.ClearAllPools();
                Directory.Delete(tempDir, recursive: true);
            }
            catch { }

            try
            {
                Directory.CreateDirectory(Log.AppDataDir);
                File.WriteAllLines(Path.Combine(Log.AppDataDir, "selftest.log"), lines);
            }
            catch { }
        }

        return passed;
    }

    private static void Check(bool condition, string name, List<string> lines)
    {
        if (!condition) throw new Exception("FAILED: " + name);
        lines.Add("ok: " + name);
    }

    /// <summary>Write the live database contents to dump.log (supports debugging a user's install).</summary>
    public static void DumpLiveData()
    {
        var lines = new List<string>();
        try
        {
            var dbPath = Path.Combine(Log.AppDataDir, "sticky-notes.db");
            var db = new DatabaseService(dbPath);
            var folders = new FolderService(db);
            var notes = new NoteService(db);

            foreach (var folder in folders.GetAll())
            {
                var folderNotes = notes.GetByFolder(folder.Id);
                lines.Add($"FOLDER {folder.Id} path={folder.Name} notes={folderNotes.Count}");
                foreach (var note in folderNotes)
                    lines.Add($"  NOTE {note.Id} title='{note.Title}' updated={note.UpdatedAt} " +
                              $"pos=({note.XPosition},{note.YPosition}) size=({note.Width},{note.Height}) " +
                              $"color={note.Color} text={note.TextColor} opacity={note.Opacity:0.##} " +
                              $"ontop={note.AlwaysOnTop} pinned={note.Pinned} locked={note.Locked}");
            }

            var trashed = notes.GetTrashedWithFolders();
            lines.Add($"TRASH {trashed.Count}");
            foreach (var item in trashed)
                lines.Add($"  NOTE {item.Note.Id} title='{item.Note.DisplayTitle}' folder={item.FolderName}");
        }
        catch (Exception ex)
        {
            lines.Add("DUMP FAIL: " + ex);
        }
        finally
        {
            try
            {
                Directory.CreateDirectory(Log.AppDataDir);
                File.WriteAllLines(Path.Combine(Log.AppDataDir, "dump.log"), lines);
            }
            catch { }
        }
    }
}
