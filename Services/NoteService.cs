using Microsoft.Data.Sqlite;
using WowSticky.Models;

namespace WowSticky.Services;

public class NoteService
{
    private readonly DatabaseService _db;

    public NoteService(DatabaseService db) => _db = db;

    public List<Note> GetByFolder(string folderId)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT * FROM notes
            WHERE folderId = @fid AND trashed = 0 AND archived = 0
            ORDER BY pinned DESC, updatedAt DESC
            """;
        cmd.Parameters.AddWithValue("@fid", folderId);
        return ReadNotes(cmd);
    }

    public Note? GetById(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        return ReadNotes(cmd).FirstOrDefault();
    }

    /// <summary>True when the database already contains a note (including trash).</summary>
    public bool HasAnyNote()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM notes)";
        return Convert.ToInt64(cmd.ExecuteScalar()) != 0;
    }

    public List<Note> GetPinned()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes WHERE pinned = 1 AND trashed = 0 AND archived = 0 ORDER BY updatedAt DESC";
        return ReadNotes(cmd);
    }

    public Note Create(string folderId, double? x = null, double? y = null)
    {
        var note = new Note
        {
            FolderId = folderId,
            XPosition = x ?? 100 + Random.Shared.NextDouble() * 300,
            YPosition = y ?? 100 + Random.Shared.NextDouble() * 300,
            ZIndex = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO notes (id, folderId, title, content, color, textColor, opacity, width, height,
                xPosition, yPosition, pinned, locked, alwaysOnTop, archived, trashed, fontSize, zIndex, createdAt, updatedAt)
            VALUES (@id, @fid, @title, @content, @color, @textColor, @opacity, @width, @height,
                @x, @y, 0, 0, 1, 0, 0, 14, @z, @createdAt, @updatedAt)
            """;
        cmd.Parameters.AddWithValue("@id", note.Id);
        cmd.Parameters.AddWithValue("@fid", note.FolderId);
        cmd.Parameters.AddWithValue("@title", note.Title);
        cmd.Parameters.AddWithValue("@content", note.Content);
        cmd.Parameters.AddWithValue("@color", note.Color);
        cmd.Parameters.AddWithValue("@textColor", note.TextColor);
        cmd.Parameters.AddWithValue("@opacity", note.Opacity);
        cmd.Parameters.AddWithValue("@width", note.Width);
        cmd.Parameters.AddWithValue("@height", note.Height);
        cmd.Parameters.AddWithValue("@x", note.XPosition);
        cmd.Parameters.AddWithValue("@y", note.YPosition);
        cmd.Parameters.AddWithValue("@z", note.ZIndex);
        cmd.Parameters.AddWithValue("@createdAt", note.CreatedAt);
        cmd.Parameters.AddWithValue("@updatedAt", note.UpdatedAt);
        cmd.ExecuteNonQuery();
        return note;
    }

    public void Update(string id, string? title = null, string? content = null, string? color = null,
        int? fontSize = null, string? textColor = null)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        var sets = new List<string> { "updatedAt = @updatedAt" };
        var now = DateTime.UtcNow.ToString("o");

        if (title != null) sets.Add("title = @title");
        if (content != null) sets.Add("content = @content");
        if (color != null) sets.Add("color = @color");
        if (textColor != null) sets.Add("textColor = @textColor");
        if (fontSize.HasValue) sets.Add("fontSize = @fontSize");

        cmd.CommandText = $"UPDATE notes SET {string.Join(", ", sets)} WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", now);
        if (title != null) cmd.Parameters.AddWithValue("@title", title);
        if (content != null) cmd.Parameters.AddWithValue("@content", content);
        if (color != null) cmd.Parameters.AddWithValue("@color", color);
        if (textColor != null) cmd.Parameters.AddWithValue("@textColor", textColor);
        if (fontSize.HasValue) cmd.Parameters.AddWithValue("@fontSize", fontSize.Value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Position and size in one round trip instead of two.</summary>
    public void UpdateBounds(string id, double x, double y, double width, double height)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notes
            SET xPosition = @x, yPosition = @y, width = @w, height = @h, updatedAt = @updatedAt
            WHERE id = @id
            """;
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@x", x);
        cmd.Parameters.AddWithValue("@y", y);
        cmd.Parameters.AddWithValue("@w", width);
        cmd.Parameters.AddWithValue("@h", height);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void UpdatePosition(string id, double x, double y)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET xPosition = @x, yPosition = @y, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@x", x);
        cmd.Parameters.AddWithValue("@y", y);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void UpdateSize(string id, double w, double h)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET width = @w, height = @h, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@w", w);
        cmd.Parameters.AddWithValue("@h", h);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void SetAlwaysOnTop(string id, bool onTop)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET alwaysOnTop = @onTop, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@onTop", onTop ? 1 : 0);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>0.4–1.0. A touch of transparency keeps the desktop visible through a note.</summary>
    public void SetOpacity(string id, double opacity)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET opacity = @opacity, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@opacity", Math.Clamp(opacity, 0.4, 1.0));
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void TogglePin(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET pinned = CASE WHEN pinned = 1 THEN 0 ELSE 1 END, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void ToggleLock(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET locked = CASE WHEN locked = 1 THEN 0 ELSE 1 END, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Move to trash and stop any pending reminder.</summary>
    public void Trash(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notes
            SET trashed = 1, reminderEnabled = 0, reminderNextAt = NULL, updatedAt = @updatedAt
            WHERE id = @id
            """;
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void Restore(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET trashed = 0, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public List<Note> GetTrashed()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes WHERE trashed = 1 ORDER BY updatedAt DESC";
        return ReadNotes(cmd);
    }

    public int GetTrashCount()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM notes WHERE trashed = 1";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void EmptyTrash()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM notes WHERE trashed = 1";
        cmd.ExecuteNonQuery();
    }

    public Note Duplicate(string id)
    {
        var original = GetById(id);
        if (original == null) throw new InvalidOperationException("Note not found");

        var note = new Note
        {
            FolderId = original.FolderId,
            Title = string.IsNullOrEmpty(original.Title) ? "" : original.Title + " (Copy)",
            Content = original.Content,
            Color = original.Color,
            TextColor = original.TextColor,
            Opacity = original.Opacity,
            Width = original.Width,
            Height = original.Height,
            XPosition = original.XPosition + 24,
            YPosition = original.YPosition + 24,
            FontSize = original.FontSize,
            AlwaysOnTop = original.AlwaysOnTop,
            ZIndex = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO notes (id, folderId, title, content, color, textColor, opacity, width, height,
                xPosition, yPosition, pinned, locked, alwaysOnTop, archived, trashed, fontSize, zIndex, createdAt, updatedAt)
            VALUES (@id, @fid, @title, @content, @color, @textColor, @opacity, @width, @height,
                @x, @y, 0, 0, @onTop, 0, 0, @fs, @z, @createdAt, @updatedAt)
            """;
        cmd.Parameters.AddWithValue("@id", note.Id);
        cmd.Parameters.AddWithValue("@fid", note.FolderId);
        cmd.Parameters.AddWithValue("@title", note.Title);
        cmd.Parameters.AddWithValue("@content", note.Content);
        cmd.Parameters.AddWithValue("@color", note.Color);
        cmd.Parameters.AddWithValue("@textColor", note.TextColor);
        cmd.Parameters.AddWithValue("@opacity", note.Opacity);
        cmd.Parameters.AddWithValue("@width", note.Width);
        cmd.Parameters.AddWithValue("@height", note.Height);
        cmd.Parameters.AddWithValue("@x", note.XPosition);
        cmd.Parameters.AddWithValue("@y", note.YPosition);
        cmd.Parameters.AddWithValue("@onTop", note.AlwaysOnTop ? 1 : 0);
        cmd.Parameters.AddWithValue("@fs", note.FontSize);
        cmd.Parameters.AddWithValue("@z", note.ZIndex);
        cmd.Parameters.AddWithValue("@createdAt", note.CreatedAt);
        cmd.Parameters.AddWithValue("@updatedAt", note.UpdatedAt);
        cmd.ExecuteNonQuery();
        return note;
    }

    public void DeletePermanently(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM notes WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public int SearchCount()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM notes WHERE trashed = 0 AND archived = 0";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Search titles and bodies across every folder. Empty query returns recents.</summary>
    public List<NoteSearchResult> Search(string query, int limit = 60)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        var hasQuery = !string.IsNullOrWhiteSpace(query);

        cmd.CommandText = hasQuery
            ? """
              SELECT n.*, f.name AS folderName
              FROM notes n
              LEFT JOIN folders f ON f.id = n.folderId
              WHERE n.trashed = 0 AND n.archived = 0
                AND (n.title LIKE @q COLLATE NOCASE OR n.content LIKE @q COLLATE NOCASE)
              ORDER BY n.pinned DESC, n.updatedAt DESC
              LIMIT @limit
              """
            : """
              SELECT n.*, f.name AS folderName
              FROM notes n
              LEFT JOIN folders f ON f.id = n.folderId
              WHERE n.trashed = 0 AND n.archived = 0
              ORDER BY n.updatedAt DESC
              LIMIT @limit
              """;

        if (hasQuery) cmd.Parameters.AddWithValue("@q", "%" + query.Trim() + "%");
        cmd.Parameters.AddWithValue("@limit", Math.Clamp(limit, 1, 200));

        var results = new List<NoteSearchResult>();
        using var reader = cmd.ExecuteReader();
        var folderOrdinal = reader.GetOrdinal("folderName");
        while (reader.Read())
        {
            results.Add(new NoteSearchResult
            {
                Note = ReadNote(reader),
                FolderName = reader.IsDBNull(folderOrdinal) ? "" : reader.GetString(folderOrdinal)
            });
        }
        return results;
    }

    public List<NoteSearchResult> GetTrashedWithFolders()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT n.*, f.name AS folderName
            FROM notes n
            LEFT JOIN folders f ON f.id = n.folderId
            WHERE n.trashed = 1
            ORDER BY n.updatedAt DESC
            """;

        var results = new List<NoteSearchResult>();
        using var reader = cmd.ExecuteReader();
        var folderOrdinal = reader.GetOrdinal("folderName");
        while (reader.Read())
        {
            results.Add(new NoteSearchResult
            {
                Note = ReadNote(reader),
                FolderName = reader.IsDBNull(folderOrdinal) ? "" : reader.GetString(folderOrdinal)
            });
        }
        return results;
    }

    // ─── Reminder Methods ─────────────────────────────────────

    public List<Note> GetReminders()
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT * FROM notes
            WHERE reminderEnabled = 1 AND reminderNextAt IS NOT NULL AND reminderNextAt != ''
              AND trashed = 0 AND archived = 0
            """;
        return ReadNotes(cmd);
    }

    public void UpdateReminder(string id, bool enabled, string? nextAt, string interval)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET reminderEnabled = @enabled, reminderNextAt = @nextAt, reminderInterval = @interval, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@enabled", enabled ? 1 : 0);
        cmd.Parameters.AddWithValue("@nextAt", nextAt ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@interval", interval);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void UpdateReminderNextAt(string id, string? nextAt)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET reminderNextAt = @nextAt, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@nextAt", nextAt ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Ring again at a later time (5 minutes, 10 minutes, 1 hour...).</summary>
    public void SnoozeReminder(string id, DateTime nextAt)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET reminderEnabled = 1, reminderNextAt = @nextAt, updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@nextAt", nextAt.ToString("o"));
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void DisableReminder(string id)
    {
        using var conn = _db.CreateConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET reminderEnabled = 0, reminderNextAt = NULL, reminderInterval = 'once', updatedAt = @updatedAt WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@updatedAt", DateTime.UtcNow.ToString("o"));
        cmd.ExecuteNonQuery();
    }

    public void RemoveReminder(string id) => DisableReminder(id);

    // ─── Reading ──────────────────────────────────────────────

    private static List<Note> ReadNotes(SqliteCommand cmd)
    {
        var list = new List<Note>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(ReadNote(reader));
        return list;
    }

    private static Note ReadNote(SqliteDataReader reader)
    {
        return new Note
        {
            Id = reader.GetString(reader.GetOrdinal("id")),
            FolderId = reader.GetString(reader.GetOrdinal("folderId")),
            Title = reader.GetString(reader.GetOrdinal("title")),
            Content = reader.GetString(reader.GetOrdinal("content")),
            Color = reader.GetString(reader.GetOrdinal("color")),
            TextColor = reader.GetString(reader.GetOrdinal("textColor")),
            Opacity = reader.GetDouble(reader.GetOrdinal("opacity")),
            Width = reader.GetDouble(reader.GetOrdinal("width")),
            Height = reader.GetDouble(reader.GetOrdinal("height")),
            XPosition = reader.GetDouble(reader.GetOrdinal("xPosition")),
            YPosition = reader.GetDouble(reader.GetOrdinal("yPosition")),
            Pinned = reader.GetInt32(reader.GetOrdinal("pinned")) == 1,
            Locked = reader.GetInt32(reader.GetOrdinal("locked")) == 1,
            Archived = reader.GetInt32(reader.GetOrdinal("archived")) == 1,
            Trashed = reader.GetInt32(reader.GetOrdinal("trashed")) == 1,
            FontSize = reader.GetInt32(reader.GetOrdinal("fontSize")),
            ZIndex = reader.GetInt64(reader.GetOrdinal("zIndex")),
            CreatedAt = reader.GetString(reader.GetOrdinal("createdAt")),
            UpdatedAt = reader.GetString(reader.GetOrdinal("updatedAt")),
            ReminderEnabled = reader.GetInt32(reader.GetOrdinal("reminderEnabled")) == 1,
            ReminderNextAt = reader.IsDBNull(reader.GetOrdinal("reminderNextAt"))
                ? null
                : reader.GetString(reader.GetOrdinal("reminderNextAt")),
            ReminderInterval = reader.IsDBNull(reader.GetOrdinal("reminderInterval"))
                ? "once"
                : reader.GetString(reader.GetOrdinal("reminderInterval")),
            AlwaysOnTop = reader.GetInt32(reader.GetOrdinal("alwaysOnTop")) == 1
        };
    }
}
