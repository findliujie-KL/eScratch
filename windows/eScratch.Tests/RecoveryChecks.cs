using System.IO;
using eScratch;
internal static class RecoveryChecks
{
    public static void Run(string folder, Action<bool,string> check)
    {
        var path = Path.Combine(folder, "recovery");
        var now = DateTimeOffset.UtcNow;
        var store = new StateStore(path, () => now);
        store.SavePinnedCopy("first 中文");
        var id = store.State.History.Single().Id;
        store.OpenNote(id, "");
        store.SaveDraft("second");
        now = now.AddMinutes(10).AddSeconds(-1);
        store.SaveDraft("third");
        var saved = new StateStore(path).State.History.Single();
        check(saved.Text == "third" && saved.Versions.Single().Text == "first 中文", "Rapid edits autosave but keep just the session original");
        now = now.AddSeconds(1);
        store.SaveDraft("third");
        check(store.State.History.Single().Versions.Count == 1, "Idle saves do not create versions");
        store.SaveDraft("fourth");
        check(store.State.History.Single().Versions.First().Text == "third", "Changed save at ten minutes checkpoints prior text");
        store.StartScratch("fourth");
        store.OpenNote(id, "");
        store.SaveDraft("third");
        check(store.State.History.Single().Versions.Count == 3 && store.State.History.Single().Versions.First().Text == "fourth", "Reopening captures a new session original");
        store.SaveDraft("fourth");
        now = now.AddMinutes(10);
        store.SaveDraft("third");
        check(store.State.History.Single().Versions.Count == 3, "Repeated checkpoint text is skipped");
        store.TogglePin(id);
        store.SaveDraft("unpinned edit");
        check(store.State.History.Single().Versions.Count == 3, "Unpinned edits skip versions");
        store.SaveDraft("third");
        store.TogglePin(id);
        var old = new StateStore(path).State.History.Single().Versions.Last();
        store.RestoreVersion(id, old);
        check(store.State.Draft == "first 中文" && store.State.History.Single().Versions.First().Text == "third", "Restoring older pinned text is reversible");
        var stale = new StateStore(path);
        store.SaveDraft("winning edit");
        try { stale.SaveDraft("losing edit"); throw new Exception("Stale writer was allowed"); }
        catch (ProfileChangedException) { }
        stale.ResolveConflict("losing edit");
        check(stale.State.Draft == "winning edit" && stale.State.History.Any(n => n.Pinned && n.Text == "losing edit"), "Both conflicting edits survive reload");
        var export = Path.Combine(folder, "export.json");
        stale.ExportNotes(export, "independent draft");
        var dest = new StateStore(Path.Combine(folder,"import"), () => now);
        dest.State.Settings.HistoryLimit = 1;
        dest.Remember("keep history");
        dest.SaveDraft("keep draft");
        check(dest.ImportNotes(export) == 3 && dest.ImportNotes(export) == 0 && dest.State.Draft == "keep draft" &&
            dest.State.History.Any(n => n.Text == "keep history") && dest.State.History.Single(n => n.Id == id).Versions.Count > 0, "Import keeps existing data, versions and independent draft without duplicate reimport");
        dest.OpenNote(id, "");
        for (int i=0;i<35;i++)
        {
            foreach (var f in Directory.GetFiles(dest.BackupFolder,"snapshot-*.json")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-2));
            now = now.AddMinutes(10);
            dest.SaveDraft("version " + i);
        }
        check(Directory.GetFiles(dest.BackupFolder, "snapshot-*.json").Length == 14 && dest.State.History.Single(n => n.Id == id).Versions.Count == 30, "Backups and versions rotate at their limits");
        File.WriteAllText(Path.Combine(dest.DirectoryPath,"state.json"), "{broken");
        var recovered = new StateStore(dest.DirectoryPath);
        check(recovered.State.Draft == "version 33" && recovered.State.ActiveNoteId == id, "Corrupt profile recovers previous save and active note");
    }
}
