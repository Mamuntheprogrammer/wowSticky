namespace WowSticky.Models;

public class Note
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string FolderId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string Color { get; set; } = "#F5F0E8";
    public string TextColor { get; set; } = "#000000";
    public double Opacity { get; set; } = 0.95;
    public double Width { get; set; } = 340;
    public double Height { get; set; } = 380;
    public double XPosition { get; set; }
    public double YPosition { get; set; }
    public bool Pinned { get; set; }
    public bool Locked { get; set; }
    public bool AlwaysOnTop { get; set; } = true;
    public bool Archived { get; set; }
    public bool Trashed { get; set; }
    public int FontSize { get; set; } = 14;
    public long ZIndex { get; set; }
    public bool ReminderEnabled { get; set; }
    public string? ReminderNextAt { get; set; }
    public string ReminderInterval { get; set; } = "once";
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("o");
    public string UpdatedAt { get; set; } = DateTime.UtcNow.ToString("o");

    /// <summary>Display title used by lists when the note has no title.</summary>
    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled" : Title;

    /// <summary>Single-line preview of the note body.</summary>
    public string Preview
    {
        get
        {
            var text = (Content ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length == 0) return "(empty)";
            return text.Length <= 160 ? text : text[..157] + "…";
        }
    }
}

public sealed class NoteSearchResult
{
    public required Note Note { get; init; }
    public string FolderName { get; init; } = "";
    public string FolderDisplayName
    {
        get
        {
            if (string.IsNullOrEmpty(FolderName)) return "";
            var trimmed = FolderName.TrimEnd('\\', '/');
            var name = System.IO.Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(name) ? FolderName : name;
        }
    }

    public string UpdatedLabel => DateTime.TryParse(Note.UpdatedAt, out var dt)
        ? dt.ToLocalTime().ToString("g")
        : "";
}
