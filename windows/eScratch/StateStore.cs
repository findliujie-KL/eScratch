using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace eScratch;
public sealed class Settings
{
    public string Shortcut { get; set; } = "Control+J";
    public string NewShortcut { get; set; } = "Control+T";
    public string MarkdownShortcut { get; set; } = "Control+Shift+V";
    public bool ShowWordCount { get; set; } = true;
    public bool CopyOnHide { get; set; }
    public bool OpenNearPointer { get; set; }
    public bool ReopenLastScratch { get; set; }
    public bool FormattedView { get; set; }
    public string ScratchFontFamily { get; set; } = "Cascadia Code, Consolas";
    public string ChineseFallbackFontFamily { get; set; } = "";
    public string LastLatinFontFamily { get; set; } = "Cascadia Code, Consolas";
    public double ScratchFontSize { get; set; } = 14;
    public bool AlwaysOnTop { get; set; }
    public string IndentType { get; set; } = "space";
    public int IndentSize { get; set; } = 2;
    public bool ShowWhitespace { get; set; }
    public int HistoryLimit { get; set; } = 10;
    public bool LightTheme { get; set; } = true;
    public string PaperTheme { get; set; } = "Book paper";
    public string ScratchAlignment { get; set; } = "Justify";
    public double TextureIntensity { get; set; } = 28;
    public List<string> OcrLanguages { get; set; } = ["eng"];
    public bool JoinWrappedOcrLines { get; set; } = true;
}
public sealed record HistoryEntry(string Id, string Text, DateTimeOffset CreatedAt)
{
    public List<NoteVersion> Versions { get; init; } = [];
    public bool Pinned { get; init; }
    public DateTimeOffset? DeletedAt { get; init; }
    // Board-only display state; never saved.
    [JsonIgnore] public bool IsActive { get; init; }
    [JsonIgnore] public string Match { get; init; } = "";
    [JsonIgnore] public bool IsDeleted => DeletedAt.HasValue;
    [JsonIgnore] public string PinToolTip => Pinned ? "Unpin history entry" : "Pin history entry";
    [JsonIgnore] public string Preview => Text.Replace('\r', ' ').Replace('\n', ' ');
    [JsonIgnore] public string DisplayText => string.IsNullOrWhiteSpace(Text) ? "Empty note" : Text;
    [JsonIgnore] public string Date => DeletedAt.HasValue ? "Expires " + DeletedAt.Value.AddDays(30).ToLocalTime().ToString("d") : CreatedAt.ToLocalTime().ToString("g");
    [JsonIgnore] public string OpenToolTip => IsDeleted ? "Restore this pinned note" : "Open this note";
}
public sealed class AppState
{
    public Settings Settings { get; set; } = new();
    public List<HistoryEntry> History { get; set; } = [];
    public List<HistoryEntry> DeletedPinnedNotes { get; set; } = [];
    public string Draft { get; set; } = "";
    public string? ActiveNoteId { get; set; }
}
public sealed partial class StateStore
{
    public static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };
    public string DirectoryPath { get; }
    public AppState State { get; private set; } = new();
    public string? Warning { get; private set; }
    private readonly Func<DateTimeOffset> utcNow;
    private DateTimeOffset? lastCheckpoint;
    public StateStore(string? directory = null, Func<DateTimeOffset>? utcNow = null)
    {
        this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "eScratch", "Wpf");
        Directory.CreateDirectory(DirectoryPath);
        var path = Path.Combine(DirectoryPath, "state.json");
        baseline = ReadCurrent();
        if (baseline != null)
        {
            try { State = JsonSerializer.Deserialize<AppState>(baseline, JsonOptions) ?? throw new JsonException(); }
            catch (JsonException)
            {
                File.Copy(path, path + ".corrupt-" + DateTime.UtcNow.Ticks);
                invalidBaseline = true;
                Warning = "Unreadable saved data was backed up. Defaults have been restored.";
            }
        }
        if (baseline == null || invalidBaseline)
        {
            if (RecoverLatest()) Warning = "Recovered notes from the latest available backup.";
            else if (baseline == null && directory == null) ImportElectron();
        }
        Normalize();
        PurgeDeletedNotes();
    }
    private void ImportElectron()
    {
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (var name in new[] { "eScratch", "escratch", "one-time-editor" })
        {
            var folder = Path.Combine(roaming, name);
            if (!File.Exists(Path.Combine(folder, "config.json"))) continue;
            try
            {
                State.Settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(folder, "config.json")), JsonOptions) ?? new();
                if (File.Exists(Path.Combine(folder, "history.json")))
                    State.History = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(Path.Combine(folder, "history.json")), JsonOptions) ?? [];
                // Language data differs between engines; English is available immediately.
                State.Settings.OcrLanguages = ["eng"];
                Warning = "Imported Electron settings and history. Additional OCR languages can be downloaded in Settings.";
            }
            catch (JsonException) { Warning = "Electron data could not be imported; the original files are unchanged."; }
            break;
        }
    }
    private void Normalize()
    {
        State.DeletedPinnedNotes ??= [];
        State.Settings ??= new(); State.History ??= []; State.Draft ??= "";
        var s = State.Settings;
        if (!new[] { "Left", "Center", "Justify" }.Contains(s.ScratchAlignment)) s.ScratchAlignment = "Justify";
        if (!PaperThemes.Names.Contains(s.PaperTheme)) s.PaperTheme = "Book paper";
        s.TextureIntensity = double.IsNaN(s.TextureIntensity) || double.IsInfinity(s.TextureIntensity) ? 28 : Math.Max(0, Math.Min(100, s.TextureIntensity));
        s.Shortcut = ValidShortcut(s.Shortcut, "Control+J");
        s.NewShortcut = ValidShortcut(s.NewShortcut, "Control+T");
        s.MarkdownShortcut = ValidShortcut(s.MarkdownShortcut, "Control+Shift+V");
        s.HistoryLimit = Math.Max(1, Math.Min(1000, s.HistoryLimit));
        if (string.IsNullOrWhiteSpace(s.ScratchFontFamily)) s.ScratchFontFamily = "Cascadia Code, Consolas";
        s.ChineseFallbackFontFamily = s.ChineseFallbackFontFamily?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(s.LastLatinFontFamily)) s.LastLatinFontFamily = "Cascadia Code, Consolas";
        if (double.IsNaN(s.ScratchFontSize) || double.IsInfinity(s.ScratchFontSize)) s.ScratchFontSize = 14;
        s.ScratchFontSize = Math.Max(8, Math.Min(48, s.ScratchFontSize));
        if (!new[] { 2, 4, 6, 8 }.Contains(s.IndentSize)) s.IndentSize = 2;
        s.OcrLanguages ??= ["eng"];
        var validHistory = State.History.Where(h => h != null && !h.IsDeleted &&
            (h.Pinned || h.Id == State.ActiveNoteId || !string.IsNullOrWhiteSpace(h.Text)))
            .Select(h => h.Text == null ? h with { Text = "" } : h).ToList();
        if (string.IsNullOrEmpty(State.ActiveNoteId) || !validHistory.Any(h => h.Id == State.ActiveNoteId)) State.ActiveNoteId = null;
        // Keep an opened note even if it is unpinned while editing. It still occupies
        // one history slot, and becomes subject to normal trimming when detached.
        var unpinned = validHistory.Where(h => !h.Pinned).OrderByDescending(h => h.Id == State.ActiveNoteId)
            .ThenByDescending(h => h.CreatedAt).Take(s.HistoryLimit).OrderByDescending(h => h.CreatedAt);
        State.History = validHistory.Where(h => h.Pinned).OrderByDescending(h => h.CreatedAt).Concat(unpinned).ToList();
    }
    private static string ValidShortcut(string? value, string fallback)
    {
        try { if (!string.IsNullOrWhiteSpace(value) && Hotkey.Parse(value!).Modifiers != System.Windows.Input.ModifierKeys.None) return value!; }
        catch (Exception) { }
        return fallback;
    }
    public void Save()
    {
        Normalize();
        SaveProtected();
    }
    // Editor transitions are a single persisted change. On failure the caller can
    // keep displaying the current text and retry without losing or duplicating it.
    private void ChangeNotes(Action change)
    {
        var history = State.History.ToList();
        var bin = State.DeletedPinnedNotes.ToList();
        var draft = State.Draft;
        var activeNoteId = State.ActiveNoteId;
        var checkpoint = lastCheckpoint;
        try
        {
            change();
            Save();
            if (State.ActiveNoteId != activeNoteId || !State.History.Any(n => n.Id == activeNoteId && n.Pinned))
                lastCheckpoint = null;
        }
        catch
        {
            lastCheckpoint = checkpoint;
            State.History = history; State.DeletedPinnedNotes = bin;
            State.Draft = draft; State.ActiveNoteId = activeNoteId;
            throw;
        }
    }
    private bool UpdateDraft(string text)
    {
        State.Draft = text;
        var index = State.ActiveNoteId == null ? -1 : State.History.FindIndex(e => e.Id == State.ActiveNoteId && !e.IsDeleted);
        if (index < 0) { State.ActiveNoteId = null; return false; }
        var note = State.History[index];
        if (note.Text == text) return true;
        var now = utcNow();
        // Autosave every change. Only checkpoint the original and the text before
        // the first changed save after each ten-minute interval.
        if (note.Pinned && (lastCheckpoint == null || now - lastCheckpoint.Value >= TimeSpan.FromMinutes(10)))
        {
            note = PreserveVersion(note, now);
            lastCheckpoint = now;
        }
        State.History[index] = note with { Text = text };
        return true;
    }
    private void ArchiveScratch(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            State.History.Insert(0, new HistoryEntry(Guid.NewGuid().ToString("N"), text, DateTimeOffset.Now));
    }
    public void SaveDraft(string text) => ChangeNotes(() => UpdateDraft(text));
    public void StartScratch(string currentText)
    {
        ChangeNotes(() =>
        {
            if (!UpdateDraft(currentText)) ArchiveScratch(currentText);
            State.Draft = ""; State.ActiveNoteId = null;
        });
    }
    public void OpenNote(string id, string currentText, bool asNewScratch = false)
    {
        ChangeNotes(() =>
        {
            var linked = UpdateDraft(currentText);
            // Read after the flush: the selected card can contain an older copy of
            // the very note being edited. Capture before history-limit trimming.
            var entry = State.History.FirstOrDefault(e => e.Id == id && !e.IsDeleted)
                ?? throw new InvalidOperationException("This note is no longer available.");
            var keepLink = !asNewScratch && (entry.Pinned || (linked && State.ActiveNoteId == id));
            if (!linked) ArchiveScratch(currentText);
            State.Draft = entry.Text;
            State.ActiveNoteId = keepLink ? entry.Id : null;
            lastCheckpoint = null;
        });
    }
    public void Remember(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        ChangeNotes(() => ArchiveScratch(text));
    }
    public void TogglePin(string id)
    {
        var index = State.History.FindIndex(entry => entry.Id == id);
        if (index < 0) return;
        ChangeNotes(() => State.History[index] = State.History[index] with { Pinned = !State.History[index].Pinned });
    }
    public void SavePinnedCopy(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        ChangeNotes(() => State.History.Insert(0, new HistoryEntry(Guid.NewGuid().ToString("N"), text, DateTimeOffset.Now) { Pinned = true }));
    }
    public void ClearUnpinned()
    {
        ChangeNotes(() =>
        {
            State.History.RemoveAll(e => !e.Pinned);
            if (!State.History.Any(e => e.Id == State.ActiveNoteId)) State.ActiveNoteId = null;
        });
    }
    public bool PurgeDeletedNotes()
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-30);
        var previous = State.DeletedPinnedNotes;
        var retained = previous.Where(e => e != null && e.DeletedAt.HasValue && e.DeletedAt.Value > cutoff).ToList();
        if (retained.Count == previous.Count) return false;
        State.DeletedPinnedNotes = retained;
        try { Save(); } catch { State.DeletedPinnedNotes = previous; throw; }
        return true;
    }
    public HistoryEntry? DeleteNote(string id)
    {
        var entry = State.History.FirstOrDefault(e => e.Id == id);
        if (entry == null) return null;
        ChangeNotes(() =>
        {
            State.History.Remove(entry);
            if (entry.Pinned) State.DeletedPinnedNotes.Insert(0, entry with { DeletedAt = DateTimeOffset.UtcNow });
            if (State.ActiveNoteId == id) State.ActiveNoteId = null;
        });
        return entry;
    }
    // Unpinned notes skip the bin, so the caller keeps them while undo is offered.
    // Returns how many are back; the history limit can still drop the oldest.
    public int UndoDelete(IReadOnlyCollection<HistoryEntry> entries, string? activeNoteId = null)
    {
        ChangeNotes(() =>
        {
            State.History.AddRange(entries.Where(e => State.History.All(n => n.Id != e.Id)).ToList());
            // Reattach only while the editor still shows that note's text.
            if (State.ActiveNoteId == null && entries.Any(e => e.Id == activeNoteId && e.Text == State.Draft))
                State.ActiveNoteId = activeNoteId;
        });
        return entries.Count(e => State.History.Any(n => n.Id == e.Id));
    }
    public void RestoreDeletedNote(string id)
    {
        PurgeDeletedNotes();
        var entry = State.DeletedPinnedNotes.FirstOrDefault(e => e.Id == id);
        if (entry == null) return;
        var history = State.History.ToList();
        var bin = State.DeletedPinnedNotes.ToList();
        State.DeletedPinnedNotes.Remove(entry);
        State.History.Insert(0, entry with { DeletedAt = null, Pinned = true });
        try { Save(); } catch { State.History = history; State.DeletedPinnedNotes = bin; throw; }
    }
    public bool RestoreDefaults(Func<string, bool> registerShortcut)
    {
        var defaults = new Settings();
        if (!registerShortcut(defaults.Shortcut)) return false;
        var previous = State.Settings;
        var history = State.History.ToList();
        try { State.Settings = defaults; Save(); }
        catch
        {
            State.Settings = previous; State.History = history;
            registerShortcut(previous.Shortcut);
            throw;
        }
        return true;
    }
}
