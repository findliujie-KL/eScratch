using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using eScratch;

internal static class HistoryPageChecks
{
    public static void Run(MainWindow window, StateStore store, Action<bool, string> report)
    {
        // Report every failure from one run; UI runs are slow to repeat.
        var failures = new System.Collections.Generic.List<string>();
        RunAll(window, store, (passed, label) => { if (passed) report(true, label); else { failures.Add(label); Console.WriteLine("FAIL: " + label); } });
        report(failures.Count == 0, "History page: " + (failures.Count == 0 ? "all checks" : string.Join("; ", failures)));
    }
    private static void RunAll(MainWindow window, StateStore store, Action<bool, string> check)
    {
        T Find<T>(string name) => (T)window.FindName(name);
        object? Invoke(string method, params object[] arguments) => typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, arguments);
        void Press(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var editor = Find<TextEditor>("Editor");
        var board = Find<ListBox>("HistoryList");
        var search = Find<TextBox>("HistorySearch");
        var summary = Find<TextBlock>("HistorySummary");
        var sidebar = Find<Border>("HistorySidebar");
        var undoBar = Find<Border>("UndoBar");
        var content = (FrameworkElement)window.Content;
        void Layout(double width, double height) { content.Measure(new Size(width, height)); content.Arrange(new Rect(0, 0, width, height)); content.UpdateLayout(); }
        string[] Ids() => board.Items.Cast<HistoryEntry>().Select(e => e.Id).ToArray();
        void Delete(string id) => Invoke("DeleteClick", new Button { Tag = board.Items.Cast<HistoryEntry>().Single(e => e.Id == id) }, new RoutedEventArgs());

        Invoke("BackClick", window, new RoutedEventArgs());
        store.State.History.Clear(); store.State.DeletedPinnedNotes.Clear();
        store.State.ActiveNoteId = null; editor.Text = "";
        store.State.Settings.PaperTheme = "Book paper"; store.State.Settings.LightTheme = true; store.State.Settings.HistoryLimit = 10;
        Invoke("ApplySettings");
        var now = DateTimeOffset.Now;
        store.State.History.AddRange(new[]
        {
            new HistoryEntry("pin-venue", "Venue notes\n\nThursday works. Ask for the smaller room and confirm parking.", now.AddDays(-9)) { Pinned = true },
            new HistoryEntry("pin-books", "Book list\n- The Design of Everyday Things\n- 设计中的设计", now.AddDays(-20)) { Pinned = true },
            new HistoryEntry("r1", "Reply to Dana about the venue: Thursday works, thanks!", now.AddMinutes(-5)),
            new HistoryEntry("r2", "Budget check\n1.5M * 60%\n3.84M / 12\nNeed the final number before Friday.", now.AddHours(-3)),
            new HistoryEntry("r3", "Shopping\n- oat milk\n- printer paper\n- batteries\n- stamps\n- a parking permit", now.AddDays(-1)),
            new HistoryEntry("r4", "下次会议\n讨论新的设计。", now.AddDays(-2)),
            new HistoryEntry("r5", "Call the dentist and reschedule to January.", now.AddDays(-3)),
        });
        store.State.DeletedPinnedNotes.Add(new HistoryEntry("binned", "Old venue quote", now.AddDays(-30)) { Pinned = true, DeletedAt = DateTimeOffset.UtcNow.AddDays(-2) });
        store.Save();

        Press(Find<Button>("RegularHistoryTab"));
        Find<TextBlock>("Status").Text = ""; // Left by the earlier failed-save checks.
        search.Text = "left over";
        Press(Find<Button>("HistoryButton"));
        check(search.Text == "" && board.Items.Count == 5, "Reopening History starts with an empty search");
        check(Find<TextBlock>("RegularHistoryCount").Text == "5" && Find<TextBlock>("PinnedHistoryCount").Text == "2" && Find<TextBlock>("DeletedHistoryCount").Text == "1",
            "History sidebar shows a count for each section");
        check(summary.Text == "5 recent notes · keeps the latest 10", "Recent notes explain the history limit");
        var clearItem = Find<MenuItem>("ClearHistoryItem");
        check(clearItem.IsEnabled && Find<Button>("HistoryMoreButton").Visibility == Visibility.Visible, "Clear unpinned is available from the More menu");

        Layout(700, 500);
        check((string)sidebar.Tag == "Wide" && Find<TextBlock>("RegularHistoryCount").IsVisible == window.IsVisible && sidebar.ActualWidth == 132, "Default window shows a labelled sidebar");
        var fullyVisible = Enumerable.Range(0, board.Items.Count).Select(i => (ListBoxItem)board.ItemContainerGenerator.ContainerFromIndex(i))
            .Count(item => item.TranslatePoint(new Point(0, item.ActualHeight), board).Y <= board.ActualHeight);
        check(fullyVisible >= 4, "Default window fits at least four complete note cards");
        Save(content, 700, 500, "recent");
        Layout(520, 360);
        check((string)sidebar.Tag == "Compact" && sidebar.ActualWidth == 48 && Find<TextBlock>("RegularHistoryCount").Visibility == Visibility.Collapsed, "Narrow window reduces the sidebar to icons");
        Save(content, 520, 360, "compact");
        Layout(700, 500);

        search.Text = "VENUE";
        check(Ids().SequenceEqual(new[] { "r1", "pin-venue" }) && summary.Text == "2 matches in Recent and Pinned · 1 more in the Bin", "Search covers recent and pinned notes and mentions Bin matches");
        search.Text = "parking";
        Layout(700, 500);
        TextBlock Preview(int index) => Descendants(board.ItemContainerGenerator.ContainerFromIndex(index)).OfType<TextBlock>().First(t => NotePreview.GetEntry(t) != null);
        check(board.Items.Count == 2 && Preview(0).Inlines.OfType<Run>().Count(r => r.Text == "parking" && r.Background != null) == 1, "Search highlights matches on the card");
        check(NotePreview.Excerpt(store.State.History.Single(n => n.Id == "r3").Text, "parking").StartsWith("…- a parking"), "Search preview jumps to a match below the visible lines");
        check(NotePreview.Excerpt("Short parking note", "parking") == "Short parking note" && NotePreview.Excerpt("Short", "") == "Short", "Search preview keeps the start of a note when the match is already visible");
        check(NotePreview.Excerpt(string.Concat(Enumerable.Repeat("😀", 400)) + "x", "x").IndexOf('\uFFFD') < 0 && !char.IsLowSurrogate(NotePreview.Excerpt(string.Concat(Enumerable.Repeat("😀", 400)) + "bx", "x")[1]),
            "Search preview never splits an emoji");
        Save(content, 700, 500, "search");
        search.Text = "venue";
        Press(Find<Button>("DeletedHistoryTab"));
        check(search.Text == "venue" && Ids().SequenceEqual(new[] { "binned" }), "Moving to the Bin keeps the search");
        Press(Find<Button>("PinnedHistoryTab"));
        check(search.Text == "" && Ids().SequenceEqual(new[] { "pin-venue", "pin-books" }), "Choosing Pinned leaves search and shows only pinned notes");
        check(Find<Button>("HistoryMoreButton").Visibility == Visibility.Collapsed, "Clear unpinned is not offered outside Recent");

        string[] Menu(HistoryEntry entry) => ((System.Collections.IEnumerable)Invoke("NoteMenu", entry)!).OfType<MenuItem>().Select(i => (string)i.Header).ToArray();
        check(Menu(store.State.History.Single(n => n.Id == "r1")).SequenceEqual(new[] { "Open", "Copy text", "Pin", "Delete" }), "Unpinned notes have a context menu");
        check(Menu(store.State.History.Single(n => n.Id == "pin-books")).SequenceEqual(new[] { "Open", "Open as new scratch", "Copy text", "Version history", "Unpin", "Move to bin…" }), "Pinned notes keep their extra menu actions");
        check(Menu(store.State.DeletedPinnedNotes[0]).SequenceEqual(new[] { "Restore", "Copy text" }), "Binned notes can be restored from their context menu");

        Press(Find<Button>("RegularHistoryTab"));
        var before = store.State.History.Single(n => n.Id == "r3");
        Find<TextBlock>("Status").Text = "Earlier message";
        Delete("r3"); Delete("r2");
        check(Ids().SequenceEqual(new[] { "r1", "r4", "r5" }) && undoBar.Visibility == Visibility.Visible && Find<TextBlock>("UndoText").Text == "2 notes deleted", "Deleting unpinned notes offers one combined undo");
        check(Find<TextBlock>("Status").Text == "", "Offering undo clears older messages that could cover it");
        Layout(700, 500);
        Save(content, 700, 500, "undo");
        Press(Find<Button>("UndoButton"));
        var reloaded = new StateStore(store.DirectoryPath).State.History;
        check(Ids().SequenceEqual(new[] { "r1", "r2", "r3", "r4", "r5" }) && undoBar.Visibility == Visibility.Collapsed &&
            reloaded.Single(n => n.Id == "r3").Text == before.Text && reloaded.Single(n => n.Id == "r3").CreatedAt == before.CreatedAt, "Undo restores deleted notes in place with their original dates and saves them");
        Delete("r5");
        Invoke("ForgetDeleted");
        check(undoBar.Visibility == Visibility.Collapsed && store.State.History.All(n => n.Id != "r5") && store.State.DeletedPinnedNotes.Count == 1, "Expired undo leaves the unpinned note deleted");

        // An unpinned note stays linked to the editor when it was unpinned while open.
        store.OpenNote("pin-books", editor.Text); editor.Text = store.State.Draft; store.TogglePin("pin-books");
        Invoke("RefreshHistory");
        check(board.Items.Cast<HistoryEntry>().Single(n => n.IsActive).Id == "pin-books", "The note being edited is marked on the board");
        check(!File.ReadAllText(Path.Combine(store.DirectoryPath, "state.json")).Contains("IsActive"), "Board display state is not saved with notes");
        Layout(700, 500);
        Save(content, 700, 500, "editing");
        Delete("pin-books");
        check(store.State.ActiveNoteId == null, "Deleting the open note detaches the editor");
        Press(Find<Button>("UndoButton"));
        check(store.State.ActiveNoteId == "pin-books", "Undo reconnects the editor to the deleted note");
        Delete("pin-books"); editor.Text = "Something else entirely";
        Press(Find<Button>("UndoButton"));
        check(store.State.ActiveNoteId == null && store.State.History.Single(n => n.Id == "pin-books").Text.StartsWith("Book list"), "Undo never links a changed draft to the deleted note");

        store.State.Settings.HistoryLimit = 2; store.Save();
        var oldest = store.State.History.Where(n => !n.Pinned).OrderBy(n => n.CreatedAt).First();
        store.DeleteNote(oldest.Id); store.Remember("Newer note");
        check(store.UndoDelete(new[] { oldest }) == 0 && store.State.History.Count(n => !n.Pinned) == 2, "Undo respects the history limit");
        store.State.Settings.HistoryLimit = 10;

        var blocked = Path.Combine(store.DirectoryPath, "state.json.tmp");
        Directory.CreateDirectory(blocked);
        var failed = false; var count = store.State.History.Count;
        try { store.UndoDelete(new[] { oldest }); } catch (Exception) { failed = true; }
        finally { Directory.Delete(blocked); }
        check(failed && store.State.History.Count == count, "A failed undo leaves saved notes unchanged for retry");

        Invoke("RefreshHistory");
        using var source = new HwndSource(0, 0, 0, 0, 0, "eScratch key checks", IntPtr.Zero);
        bool Key(UIElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args); return args.Handled;
        }
        board.SelectedItem = null;
        check(Key(search, System.Windows.Input.Key.Down) && board.SelectedIndex == 0, "Down moves from search to the first note");
        var first = Ids()[0];
        check(Key(board, System.Windows.Input.Key.Delete) && !Ids().Contains(first) && undoBar.Visibility == Visibility.Visible, "Delete removes the selected unpinned note and offers undo");
        Press(Find<Button>("UndoButton"));
        search.Text = "dana";
        if (board.Items.Count == 0) { store.Remember("Reply to Dana"); Invoke("RefreshHistory"); }
        var expected = ((HistoryEntry)board.Items[0]).Text;
        check(Key(search, System.Windows.Input.Key.Enter) && editor.Text == expected && Find<Border>("HistoryPanel").Visibility == Visibility.Collapsed, "Enter in search opens the first match");

        store.State.Settings.LightTheme = false; Invoke("ApplySettings");
        Press(Find<Button>("HistoryButton")); search.Text = "venue"; Layout(700, 500);
        Save(content, 700, 500, "dark-search");
        store.State.Settings.LightTheme = true; Invoke("ApplySettings");
        if (Environment.GetEnvironmentVariable("ESCRATCH_KEYBOARD_CHECKS") == "1") RealKeyboard(window, store, check);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    // Opt-in: opens a real window and sends real key presses, so run it only where nobody is typing.
    private static void RealKeyboard(MainWindow window, StateStore store, Action<bool, string> check)
    {
        var board = (ListBox)window.FindName("HistoryList");
        var search = (TextBox)window.FindName("HistorySearch");
        // Not SendKeys: its Windows Forms message loop swallows arrows and Enter before WPF sees them.
        void Send(Key key, bool control = false)
        {
            void Post(Key k, bool up) => keybd_event((byte)KeyInterop.VirtualKeyFromKey(k), 0, (k is Key.Up or Key.Down or Key.Left or Key.Right or Key.Delete ? 1u : 0u) | (up ? 2u : 0u), UIntPtr.Zero);
            if (control) Post(Key.LeftCtrl, false);
            Post(key, false); Post(key, true);
            if (control) Post(Key.LeftCtrl, true);
            Pump(150);
        }
        string? FocusedNote() => (Keyboard.FocusedElement as ListBoxItem)?.DataContext is HistoryEntry entry ? entry.Id : null;
        store.State.Settings.HistoryLimit = 10;
        store.State.History.RemoveAll(n => !n.Pinned);
        for (var i = 1; i <= 5; i++) store.State.History.Add(new HistoryEntry("k" + i, "Keyboard note " + i, DateTimeOffset.Now.AddMinutes(-i)));
        store.State.History.Add(new HistoryEntry("kp", "Keyboard pinned", DateTimeOffset.Now) { Pinned = true });
        store.State.ActiveNoteId = null;
        ((TextEditor)window.FindName("Editor")).Text = "";
        store.Save();
        window.Show(); window.Activate(); Pump(500);
        check(window.IsActive, "Test window receives keyboard input");
        if (((Border)window.FindName("HistoryPanel")).Visibility == Visibility.Visible) Send(Key.H, true);
        Send(Key.H, true);
        check(search.IsKeyboardFocused && search.Text == "", "Ctrl+H focuses an empty search");
        Send(Key.D2, true);
        check(search.IsKeyboardFocused && board.Items.Cast<HistoryEntry>().All(n => n.Pinned) && board.Items.Count > 0, "Ctrl+2 shows pinned notes");
        Send(Key.D3, true); Send(Key.D1, true);
        check(board.Items.Count == 5 && search.IsKeyboardFocused, "Ctrl+1 returns to recent notes");
        Send(Key.Down);
        check(FocusedNote() == "k1", "Down focuses the first note");
        Send(Key.Right);
        check(FocusedNote() == "k2", "Right moves to the next note");
        Send(Key.Down);
        check(FocusedNote() == "k4", "Down moves to the note below");
        Send(Key.Delete);
        check(FocusedNote() == "k5" && board.Items.Count == 4, "Focus moves to the next note after a delete");
        Send(Key.Z, true);
        check(board.Items.Count == 5 && FocusedNote() != null, "Ctrl+Z restores the note and keeps focus on the board");
        Send(Key.Up); Send(Key.Up); Send(Key.Up);
        check(search.IsKeyboardFocused, "Up from the first row returns to search");
        Send(Key.Down); Send(Key.Enter);
        check(((Border)window.FindName("HistoryPanel")).Visibility == Visibility.Collapsed && ((TextEditor)window.FindName("Editor")).Text.StartsWith("Keyboard note"), "Enter opens the focused note");
        window.Hide();
    }
    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private static void Save(FrameworkElement content, int width, int height, string name)
    {
        var folder = Environment.GetEnvironmentVariable("ESCRATCH_HISTORY_PREVIEW");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        var bitmap = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(folder, "history-" + name + ".png")); encoder.Save(output);
    }
}
