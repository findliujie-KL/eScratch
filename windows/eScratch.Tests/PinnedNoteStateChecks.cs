using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using eScratch;

internal static class PinnedNoteStateChecks
{
    public static void Run(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "eScratch-pinned-edit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var store = new StateStore(folder);
            var created = DateTimeOffset.Now.AddDays(-4);
            store.State.History.Add(new HistoryEntry("first", "Original pinned text", created) { Pinned = true });
            store.State.History.Add(new HistoryEntry("second", "Second note", created.AddDays(1)) { Pinned = true });
            store.Save();
            store.OpenNote("first", "Unattached scratch");
            check(store.State.ActiveNoteId == "first" && store.State.Draft == "Original pinned text" &&
                store.State.History.Count(e => !e.Pinned) == 1, "Opening a pinned note links it and archives only the previous scratch");

            store.SaveDraft("Edited pinned text");
            var edited = store.State.History.Single(e => e.Id == "first");
            check(edited.Text == "Edited pinned text" && edited.Pinned && edited.CreatedAt == created,
                "Pinned autosave updates original identity and preserves pin and creation date");
            store = new StateStore(folder);
            check(store.State.ActiveNoteId == "first" && store.State.Draft == "Edited pinned text",
                "Active pinned note and its draft survive restart");

            store.OpenNote("first", "Latest unsaved text");
            check(store.State.Draft == "Latest unsaved text" && store.State.History.Single(e => e.Id == "first").Text == "Latest unsaved text",
                "Reopening the active note cannot reload a stale card over pending edits");
            var count = store.State.History.Count;
            store.StartScratch("Final pinned edit");
            check(store.State.Draft == "" && store.State.ActiveNoteId == null && store.State.History.Count == count &&
                store.State.History.Single(e => e.Id == "first").Text == "Final pinned edit",
                "New scratch saves back to pinned original without creating an unpinned duplicate");

            store.OpenNote("first", "");
            store.OpenNote("second", "Saved when switching");
            check(store.State.ActiveNoteId == "second" && store.State.Draft == "Second note" &&
                store.State.History.Single(e => e.Id == "first").Text == "Saved when switching" && store.State.History.Count == count,
                "Switching pinned notes saves edits to the note being left");
            store.SavePinnedCopy("Explicit pinned copy");
            check(store.State.ActiveNoteId == "second" && store.State.Draft == "Second note" && store.State.History.Count == count + 1,
                "Save pinned copy creates a distinct note without changing the active link");
            store.SaveDraft("Second changed");
            check(store.State.History.Single(e => e.Text == "Explicit pinned copy").Id != "second",
                "Later autosave updates the active original rather than the explicit pinned copy");

            store.OpenNote("second", "Latest second text", asNewScratch: true);
            check(store.State.ActiveNoteId == null && store.State.Draft == "Latest second text",
                "Open as new scratch takes latest note text but detaches editing");
            store.StartScratch("Independent copy edit");
            check(store.State.History.Any(e => !e.Pinned && e.Text == "Independent copy edit") &&
                store.State.History.Single(e => e.Id == "second").Text == "Latest second text",
                "Editing a detached copy creates regular history and preserves the pinned original");
            var snapshot = store.State.History.First(e => !e.Pinned);
            store.OpenNote(snapshot.Id, "");
            check(store.State.ActiveNoteId == null && store.State.Draft == snapshot.Text,
                "Opening ordinary history remains a detached scratch snapshot");

            store.OpenNote("first", "");
            store.SaveDraft("");
            store.StartScratch("");
            store = new StateStore(folder);
            check(store.State.History.Single(e => e.Id == "first").Text == "" &&
                store.State.History.Single(e => e.Id == "first").DisplayText == "Empty note",
                "Clearing all pinned text retains a visible empty note across new scratch and restart");

            store.OpenNote("first", "");
            store.SaveDraft("Keep editing after unpin");
            store.State.Settings.HistoryLimit = 1;
            store.TogglePin("first");
            store.Remember("A more recent scratch");
            check(store.State.ActiveNoteId == "first" && store.State.History.Any(e => e.Id == "first" && !e.Pinned),
                "Unpinning the active note retains its editing identity despite the history limit");
            store.SaveDraft("Changed after unpin");
            check(store.State.History.Single(e => e.Id == "first").Text == "Changed after unpin" && !store.State.History.Single(e => e.Id == "first").Pinned,
                "Autosave after unpin updates the same note without pinning it again");
            store.ClearUnpinned();
            check(store.State.ActiveNoteId == null && store.State.Draft == "Changed after unpin" && store.State.History.All(e => e.Pinned),
                "Clearing an active unpinned note detaches it while preserving the visible draft");

            store.OpenNote("second", "");
            store.SaveDraft("Latest text before deletion");
            store.DeleteNote("second");
            check(store.State.ActiveNoteId == null && store.State.Draft == "Latest text before deletion" &&
                store.State.DeletedPinnedNotes.Single(e => e.Id == "second").Text == "Latest text before deletion",
                "Deleting the active pinned note puts latest edits in bin and preserves a detached draft");
            store.SaveDraft("Detached after deletion");
            check(store.State.History.All(e => e.Id != "second") && store.State.DeletedPinnedNotes.Single(e => e.Id == "second").Text == "Latest text before deletion",
                "Autosave cannot resurrect or edit a deleted pinned note");

            store.State.ActiveNoteId = "missing-note";
            store.Save();
            store = new StateStore(folder);
            check(store.State.ActiveNoteId == null && store.State.Draft == "Detached after deletion",
                "A missing active note safely becomes an ordinary draft");

            var target = store.State.History.First(e => e.Pinned);
            store.OpenNote(target.Id, "");
            var before = JsonSerializer.Serialize(store.State, StateStore.JsonOptions);
            var diskBefore = File.ReadAllText(Path.Combine(folder, "state.json"));
            var blockedTemporary = Path.Combine(folder, "state.json.tmp");
            Directory.CreateDirectory(blockedTemporary);
            void FailsWithoutChangingState(Action operation, string label)
            {
                var failed = false;
                try { operation(); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                check(failed && JsonSerializer.Serialize(store.State, StateStore.JsonOptions) == before &&
                    File.ReadAllText(Path.Combine(folder, "state.json")) == diskBefore, label);
            }
            FailsWithoutChangingState(() => store.SaveDraft("Cannot save now"), "Failed autosave rolls back note and draft state");
            FailsWithoutChangingState(() => store.StartScratch("Cannot leave now"), "Failed new scratch keeps active note and original state for retry");
            FailsWithoutChangingState(() => store.OpenNote(target.Id, "Cannot switch now", true), "Failed note switch keeps active identity and original state for retry");
            FailsWithoutChangingState(() => store.DeleteNote(target.Id), "Failed deletion keeps active identity and note out of the bin");
            FailsWithoutChangingState(() => store.TogglePin(target.Id), "Failed unpin preserves active identity and pin state");
            Directory.Delete(blockedTemporary);
            store.SaveDraft("Retried successfully");
            check(new StateStore(folder).State.History.Single(e => e.Id == target.Id).Text == "Retried successfully",
                "Retry after a failed save persists edits to the same original");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
