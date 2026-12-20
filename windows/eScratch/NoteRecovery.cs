using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace eScratch;

public sealed record NoteVersion(DateTimeOffset SavedAt, string Text)
{
    public string Label => SavedAt.ToLocalTime().ToString("g") + "  ·  " + Text.Length.ToString("N0") + " characters";
}
public sealed class ProfileChangedException : IOException
{
    public ProfileChangedException() : base("The saved notes changed outside this window.") { }
}

public sealed partial class StateStore
{
    private string? baseline;
    private bool invalidBaseline;
    private string ProfilePath => Path.Combine(DirectoryPath, "state.json");
    public string BackupFolder => Path.Combine(DirectoryPath, "Backups");
    private string Previous => Path.Combine(BackupFolder, "previous.json");
    private string? ReadCurrent() => File.Exists(ProfilePath) ? File.ReadAllText(ProfilePath) : null;
    private IEnumerable<string> Snapshots() => Directory.Exists(BackupFolder)
        ? Directory.GetFiles(BackupFolder, "snapshot-*.json").OrderByDescending(x => x, StringComparer.Ordinal)
        : Enumerable.Empty<string>();
    private bool RecoverLatest()
    {
        foreach (var file in new[] { Previous }.Concat(Snapshots()))
        {
            if (!File.Exists(file)) continue;
            try
            {
                var saved = JsonSerializer.Deserialize<AppState>(File.ReadAllText(file), JsonOptions);
                if (saved?.History == null || saved.Draft == null) continue;
                State = saved;
                return true;
            }
            catch (JsonException) { }
            catch (IOException) { }
        }
        return false;
    }
    private void SaveProtected()
    {
        // Serialize writers across processes, including profiles opened through alternate paths.
        using var gate = File.Open(ProfilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (ReadCurrent() != baseline) throw new ProfileChangedException();
        var next = JsonSerializer.Serialize(State, JsonOptions);
        if (next == baseline) return;
        var temporary = ProfilePath + ".tmp";
        File.WriteAllText(temporary, next);
        if (baseline != null && !invalidBaseline)
        {
            Directory.CreateDirectory(BackupFolder);
            var snapshots = Snapshots().ToArray();
            var now = DateTime.UtcNow;
            if (snapshots.Length == 0 || now - File.GetLastWriteTimeUtc(snapshots[0]) >= TimeSpan.FromHours(1))
            {
                var file = Path.Combine(BackupFolder, "snapshot-" + now.ToString("yyyyMMdd-HHmmss-fffffff", System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(file + ".tmp", baseline);
                File.Move(file + ".tmp", file);
                foreach (var old in snapshots.Skip(13)) File.Delete(old);
            }
            File.Replace(temporary, ProfilePath, Previous, true);
        }
        else Compatibility.ReplaceFile(temporary, ProfilePath);
        baseline = next;
        invalidBaseline = false;
    }
    private static HistoryEntry PreserveVersion(HistoryEntry note, DateTimeOffset now)
    {
        if (note.Versions?.FirstOrDefault()?.Text == note.Text) return note;
        var previous = new NoteVersion(now, note.Text);
        return note with { Versions = new[] { previous }.Concat(note.Versions ?? []).Take(30).ToList() };
    }
    public void RestoreVersion(string id, NoteVersion version)
    {
        ChangeNotes(() =>
        {
            var i = State.History.FindIndex(n => n.Id == id && n.Pinned);
            if (i < 0 || !State.History[i].Versions.Contains(version)) throw new InvalidOperationException("Version no longer available.");
            if (State.History[i].Text == version.Text) return;
            var now = utcNow();
            State.History[i] = PreserveVersion(State.History[i], now) with { Text = version.Text };
            if (State.ActiveNoteId == id)
            {
                State.Draft = version.Text;
                lastCheckpoint = now;
            }
        });
    }

    // Preserve the winning profile including settings and its draft. Keep the local
    // editor text separately, even if another instance deleted its original.
    public void ResolveConflict(string localText)
    {
        var latest = new StateStore(DirectoryPath);
        if (latest.invalidBaseline || latest.baseline == null) throw new IOException("Export your notes before reopening the changed profile.");
        if (!string.IsNullOrWhiteSpace(localText) && localText != latest.State.Draft &&
            !latest.State.History.Any(n => n.Pinned && n.Text == localText)) latest.SavePinnedCopy(localText);
        State = latest.State;
        lastCheckpoint = null;
        baseline = latest.baseline;
        invalidBaseline = false;
    }

    private sealed class NoteArchive
    {
        public string? Format { get; set; }
        public List<HistoryEntry>? History { get; set; }
        public string? Draft { get; set; }
    }
    public void ExportNotes(string file, string editorText)
    {
        var path = Path.GetFullPath(file);
        if (path.Equals(Path.GetFullPath(ProfilePath), StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(Path.GetFullPath(BackupFolder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a location outside the automatic backups and saved state.");
        var archive = new NoteArchive { Format = "eScratch/1", History = State.History, Draft = editorText };
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(archive, JsonOptions));
            Compatibility.ReplaceFile(tmp, path);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public int ImportNotes(string file)
    {
        var archive = JsonSerializer.Deserialize<NoteArchive>(File.ReadAllText(file), JsonOptions);
        if (archive?.History == null || archive.Draft == null || (archive.Format != null && archive.Format != "eScratch/1"))
            throw new InvalidDataException("Choose an eScratch export or automatic backup.");
        var incoming = archive.History.ToList();
        if (incoming.Any(n => n == null || n.Text == null || n.IsDeleted || string.IsNullOrWhiteSpace(n.Id) ||
            n.CreatedAt == default || n.Versions == null || n.Versions.Any(v => v == null || v.Text == null)))
            throw new InvalidDataException("Invalid note in this file. Nothing was imported.");
        if (!string.IsNullOrWhiteSpace(archive.Draft) && archive.Draft != State.Draft && !incoming.Any(n => n.Text == archive.Draft))
            incoming.Add(new HistoryEntry(Guid.NewGuid().ToString("N"), archive.Draft, DateTimeOffset.Now) { Pinned = true });
        var added = 0;
        ChangeNotes(() =>
        {
            var slots = Math.Max(0, State.Settings.HistoryLimit - State.History.Count(n => !n.Pinned));
            var ids = new HashSet<string>(State.History.Concat(State.DeletedPinnedNotes).Select(n => n.Id));
            foreach (var n in incoming)
            {
                if (State.History.Any(h => h.Text == n.Text && (h.Pinned || !n.Pinned))) continue;
                var id = ids.Add(n.Id) ? n.Id : Guid.NewGuid().ToString("N");
                ids.Add(id);
                var pin = n.Pinned || string.IsNullOrWhiteSpace(n.Text) || slots == 0;
                if (!pin) slots--;
                State.History.Add(n with { Id = id, Pinned = pin, Versions = n.Versions.Take(30).ToList() });
                added++;
            }
        });
        return added;
    }
}
