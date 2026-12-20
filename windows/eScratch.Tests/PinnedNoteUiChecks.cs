using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using eScratch;

internal static class PinnedNoteUiChecks
{
    public static void Run(MainWindow window, StateStore store, Action<bool, string> check)
    {
        var editor = (TextEditor)window.FindName("Editor");
        var board = (ListBox)window.FindName("HistoryList");
        var indicator = (TextBlock)window.FindName("ActiveNoteStatus");
        object? Invoke(string method, params object[] arguments) => typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, arguments);
        void Click(string method, object sender) => Invoke(method, sender, new RoutedEventArgs());
        void Open(string id)
        {
            Click("HistoryTabClick", new Button { Tag = "Pinned" });
            Click("RestoreEntryClick", new Button { Tag = board.Items.Cast<HistoryEntry>().Single(e => e.Id == id) });
        }
        Click("NewClick", window);
        store.SavePinnedCopy("Original pinned text");
        var id = store.State.History.First(e => e.Text == "Original pinned text").Id;
        Open(id);
        check(store.State.ActiveNoteId == id && indicator.Text == "Editing pinned note · Saved", "Opening pinned note attaches editor and displays saved indicator");
        var settings = store.State.Settings;
        var original = (settings.PaperTheme, settings.LightTheme);
        var banner = (Border)window.FindName("NoteBanner");
        foreach (var theme in PaperThemes.Names)
        foreach (var light in new[] { true, false })
        {
            settings.PaperTheme = theme;
            settings.LightTheme = light;
            Invoke("ApplySettings");
            var palette = PaperThemes.Palette(theme, light);
            check(banner.Background.ToString() == "#FF" + palette["BannerPaper"].Substring(1)
                && indicator.Foreground.ToString() == "#FF" + palette["BannerInk"].Substring(1),
                $"Editing banner follows {theme} {(light ? "light" : "dark")}");
        }
        (settings.PaperTheme, settings.LightTheme) = original;
        Invoke("ApplySettings");
        editor.Text = "Edited pinned text";
        check(indicator.Text.EndsWith("Saving…"), "Editing pinned text immediately shows pending save");
        var clock = Stopwatch.StartNew();
        while (!indicator.Text.EndsWith("Saved") && clock.Elapsed < TimeSpan.FromSeconds(3))
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }
        check(new StateStore(store.DirectoryPath).State.History.Single(e => e.Id == id).Text == editor.Text, "Autosave updates pinned original on disk while typing");
        Click("ActiveVersionsClick", window);
        var preview = (TextBox)window.FindName("RecoveryPreview");
        check(preview.Text == "Original pinned text", "Pinned banner opens previous version preview");
        Click("RecoverClick", window);
        Click("ConfirmActionClick", window);
        check(editor.Text == "Original pinned text" && store.State.History.Single(n => n.Id == id).Versions.First().Text == "Edited pinned text", "Confirmed restore updates editor and keeps displaced text");
        Click("BackupsClick", window);
        check(preview.Text.Contains("Edited pinned text"), "Backup browser previews previous save");
        Click("RecoveryBackClick", window);
        editor.Text = "Latest pending edit";
        var beforeNew = store.State.History.Count;
        Click("NewClick", window);
        check(store.State.History.Count == beforeNew && store.State.History.Single(e => e.Id == id).Text == "Latest pending edit" && editor.Text == "" && store.State.ActiveNoteId == null,
            "New scratch flushes pending edits to pinned original without making a history duplicate");
        check(indicator.Visibility == Visibility.Collapsed, "Ordinary scratch hides editing-original indicator");
        Open(id);
        editor.Text = "Hide saves this";
        Invoke("HideToTray");
        check(new StateStore(store.DirectoryPath).State.History.Single(e => e.Id == id).Text == editor.Text, "Hiding flushes pending edits to original");
        store.State.Settings.ReopenLastScratch = true;
        Invoke("StartResumedEntry");
        check(store.State.ActiveNoteId == id && editor.Text == "Hide saves this", "Resume last scratch retains original-note connection");
        store.State.Settings.ReopenLastScratch = false;
        Invoke("StartResumedEntry");
        check(store.State.ActiveNoteId == null && editor.Text == "" && store.State.History.Count == beforeNew, "Blank resume detaches after saving without duplicating pinned note");
        Open(id);
        editor.Text = "Text for explicit copy";
        Invoke("SavePinnedCopy");
        check(store.State.ActiveNoteId == id && store.State.History.Count(e => e.Text == editor.Text && e.Pinned) == 2, "F12 copy keeps editing original and creates a distinct pinned copy");
        editor.Text = "Newer than board snapshot";
        Open(id);
        check(editor.Text == "Newer than board snapshot", "Reopening active pinned note cannot overwrite unsaved edits with stale card text");
        Click("OpenAsNewScratchClick", new MenuItem { Tag = store.State.History.Single(e => e.Id == id) });
        check(store.State.ActiveNoteId == null && editor.Text == "Newer than board snapshot", "Open as new scratch produces an independent copy");
        editor.Text = "Independent scratch edit";
        Invoke("SaveState");
        check(store.State.History.Single(e => e.Id == id).Text == "Newer than board snapshot", "Editing an independent copy preserves pinned original");
        Open(id);
        editor.Clear(); Invoke("SaveState");
        check(new StateStore(store.DirectoryPath).State.History.Single(e => e.Id == id).Text == "" && store.State.History.Single(e => e.Id == id).DisplayText == "Empty note", "Clearing pinned text retains an empty saved note");

        editor.Text = "Unsaved during disk failure";
        var blockedSavePath = Path.Combine(store.DirectoryPath, "state.json.tmp");
        Directory.CreateDirectory(blockedSavePath);
        try
        {
            Click("NewClick", window);
            check(editor.Text == "Unsaved during disk failure" && store.State.ActiveNoteId == id && indicator.Text.EndsWith("Could not save"), "Failed save blocks New and retains visible edits and original identity");
            var other = store.State.History.First(e => e.Pinned && e.Id != id);
            Open(other.Id);
            check(editor.Text == "Unsaved during disk failure" && store.State.ActiveNoteId == id, "Failed save blocks switching notes");
            Invoke("Quit");
            check(!(bool)typeof(MainWindow).GetField("quitting", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!, "Failed save prevents quitting");
        }
        finally { Directory.Delete(blockedSavePath); }
        Invoke("SaveState");
        check(indicator.Text.EndsWith("Saved"), "Saved indicator recovers after disk writes succeed");
        Click("PinHistoryClick", new Button { Tag = store.State.History.Single(e => e.Id == id) });
        editor.Text = "Editing after unpin"; Invoke("SaveState");
        check(store.State.ActiveNoteId == id && !store.State.History.Single(e => e.Id == id).Pinned && indicator.Text.StartsWith("Editing saved note"), "Unpinning active note keeps edits attached without re-pinning");
        Click("PinHistoryClick", new Button { Tag = store.State.History.Single(e => e.Id == id) });
        editor.Text = "Latest text before delete";
        Click("DeleteClick", new Button { Tag = store.State.History.Single(e => e.Id == id) });
        Click("ConfirmActionClick", window);
        check(store.State.ActiveNoteId == null && store.State.DeletedPinnedNotes.Single(e => e.Id == id).Text == "Latest text before delete", "Deleting active pinned note includes latest edits in bin and detaches editor");
        editor.Text = "Scratch after deletion"; Invoke("SaveState");
        check(!store.State.History.Any(e => e.Id == id) && store.State.DeletedPinnedNotes.Single(e => e.Id == id).Text == "Latest text before delete", "Later autosave never resurrects deleted pinned note");
    }
}
