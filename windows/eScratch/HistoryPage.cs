using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;

namespace eScratch;

public partial class MainWindow
{
    private string historySection = "History";
    private readonly List<HistoryEntry> undoNotes = new();
    private string? undoActiveNoteId;
    private readonly DispatcherTimer undoTimer = new() { Interval = TimeSpan.FromSeconds(8) };

    private void RefreshHistory()
    {
        if (HistoryList == null || HistorySearch == null) return;
        var query = HistorySearch.Text.Trim();
        var searching = query.Length > 0;
        var inBin = historySection == "Bin";
        bool Matches(HistoryEntry entry) => entry.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        var history = store.State.History;
        var bin = store.State.DeletedPinnedNotes;
        // Searching covers Recent and Pinned together, so a match is never hidden in the other section.
        var source = inBin ? bin.OrderByDescending(e => e.DeletedAt) :
            searching ? history.OrderByDescending(e => e.CreatedAt) : history.Where(e => e.Pinned == (historySection == "Pinned"));
        var entries = source.Where(e => !searching || Matches(e))
            .Select(e => e with { Match = query, IsActive = !e.IsDeleted && e.Id == store.State.ActiveNoteId }).ToList();

        // Replacing the items drops selection and keyboard focus; put both back.
        var hadFocus = HistoryList.IsKeyboardFocusWithin;
        var selectedId = (HistoryList.SelectedItem as HistoryEntry)?.Id;
        var selectedIndex = HistoryList.SelectedIndex;
        HistoryList.ItemsSource = entries;
        var index = entries.FindIndex(e => e.Id == selectedId);
        if (index < 0 && hadFocus && selectedIndex >= 0) index = Math.Min(selectedIndex, entries.Count - 1);
        HistoryList.SelectedIndex = index;
        if (hadFocus) FocusSelectedNote();

        EmptyHistory.Text = searching ? "No matching notes. Try another search." :
            inBin ? "Deleted pinned notes stay here for 30 days." :
            historySection == "Pinned" ? "Pin a note to keep it here." : "Your saved notes will appear here.";
        EmptyHistory.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var binMatches = searching && !inBin ? bin.Count(Matches) : 0;
        HistorySummary.Text = searching
            ? Quantity(entries.Count, "match", "matches") + (inBin ? " in the Bin" : " in Recent and Pinned") + (binMatches > 0 ? $" · {binMatches} more in the Bin" : "")
            : inBin ? Quantity(entries.Count, "deleted note", "deleted notes") + " · removed after 30 days"
            : historySection == "Pinned" ? Quantity(entries.Count, "pinned note", "pinned notes")
            : Quantity(entries.Count, "recent note", "recent notes") + $" · keeps the latest {store.State.Settings.HistoryLimit}";
        HistorySearchHint.Text = inBin ? "Search the Bin…" : "Search all notes…";

        var recentCount = history.Count(e => !e.Pinned);
        UpdateSection(RegularHistoryTab, RegularHistoryCount, "Recent", recentCount, 1);
        UpdateSection(PinnedHistoryTab, PinnedHistoryCount, "Pinned", history.Count - recentCount, 2);
        UpdateSection(DeletedHistoryTab, DeletedHistoryCount, "Bin", bin.Count, 3);
        HistoryMoreButton.Visibility = historySection == "History" && !searching ? Visibility.Visible : Visibility.Collapsed;
        ClearHistoryItem.IsEnabled = recentCount > 0;

        void UpdateSection(Button button, TextBlock count, string name, int number, int key)
        {
            // Results from both sections are showing, so neither is the current one.
            var current = (string)button.Tag == historySection && (inBin || !searching);
            button.SetResourceReference(Button.BackgroundProperty, current ? "Active" : "Panel");
            button.FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal;
            count.Text = number.ToString();
            button.ToolTip = $"{name} · {Quantity(number, "note", "notes")} (Ctrl+{key})";
            AutomationProperties.SetName(button, $"{name}, {Quantity(number, "note", "notes")}");
        }
    }
    private static string Quantity(int number, string one, string many) => number + " " + (number == 1 ? one : many);

    private void HistoryTabClick(object sender, RoutedEventArgs e) => ShowSection((string)((Button)sender).Tag);
    private void ShowSection(string section)
    {
        // Keep the words when moving to the Bin: the summary may have just pointed there.
        var keepSearch = section == "Bin";
        historySection = section;
        HistoryList.SelectedItem = null;
        if (!keepSearch) HistorySearch.Clear();
        RefreshHistory();
    }
    private void SearchHistory(object sender, TextChangedEventArgs e) => RefreshHistory();
    private void ClearHistorySearch(object sender, RoutedEventArgs e) { HistorySearch.Clear(); HistorySearch.Focus(); }
    private void HistoryPanelSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var compact = HistoryPanel.ActualWidth < 600;
        HistorySidebar.Tag = compact ? "Compact" : "Wide";
        HistorySidebar.Width = compact ? 48 : 132;
    }
    private void HistoryBoardSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Leave room for the scroll bar so it never drops a column.
        var width = Math.Max(200, HistoryList.ActualWidth - SystemParameters.VerticalScrollBarWidth - 4);
        var columns = Math.Max(1, (int)(width / 205));
        HistoryList.Tag = Math.Floor(width / columns);
    }
    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        bool wasOpen = HistoryPanel.Visibility == Visibility.Visible;
        BackClick(sender, e);
        if (wasOpen) return;
        if (!SaveState()) return;
        HistorySearch.Clear();
        RefreshHistory(); HistoryPanel.Visibility = PanelBackdrop.Visibility = Visibility.Visible;
        HistoryButton.SetResourceReference(Button.BackgroundProperty, "Active");
        HistorySearch.Focus();
    }
    private void HistoryMoreClick(object sender, RoutedEventArgs e)
    {
        HistoryMoreButton.ContextMenu.PlacementTarget = HistoryMoreButton;
        HistoryMoreButton.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        HistoryMoreButton.ContextMenu.IsOpen = true;
    }

    private bool HistoryPageKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return false;
        var section = e.Key switch
        {
            Key.D1 or Key.NumPad1 => "History",
            Key.D2 or Key.NumPad2 => "Pinned",
            Key.D3 or Key.NumPad3 => "Bin",
            _ => null
        };
        if (section != null) { ShowSection(section); HistorySearch.Focus(); return true; }
        // In the search box Ctrl+Z still undoes typing.
        if (e.Key == Key.Z && undoNotes.Count > 0 && !HistorySearch.IsKeyboardFocusWithin) { UndoDeleteClick(this, e); return true; }
        return false;
    }
    private void HistorySearchKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || HistoryList.Items.Count == 0) return;
        if (e.Key == Key.Down)
        {
            if (HistoryList.SelectedIndex < 0) HistoryList.SelectedIndex = 0;
            FocusSelectedNote();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && historySection != "Bin" && HistorySearch.Text.Trim().Length > 0)
        {
            HistoryList.SelectedIndex = 0;
            RestoreClick(sender, e);
            e.Handled = true;
        }
    }
    private void HistoryKeyDown(object sender, KeyEventArgs e)
    {
        // Let a focused card button handle Enter itself, and act on its card rather than an older selection.
        if (e.OriginalSource is Button { Tag: HistoryEntry focused })
        {
            if (e.Key == Key.Enter) return;
            HistoryList.SelectedItem = focused;
        }
        if (e.Key == Key.Enter) { RestoreClick(sender, e); e.Handled = true; }
        else if (e.Key == Key.Delete) { DeleteClick(sender, e); e.Handled = true; }
        else if (e.Key == Key.Up && Keyboard.Modifiers == ModifierKeys.None && IsOnFirstRow(HistoryList.SelectedIndex))
        { HistorySearch.Focus(); e.Handled = true; }
    }
    private bool IsOnFirstRow(int index) =>
        HistoryList.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem first &&
        HistoryList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item &&
        item.TranslatePoint(new Point(), HistoryList).Y - first.TranslatePoint(new Point(), HistoryList).Y < 1;
    private void FocusSelectedNote()
    {
        if (HistoryList.SelectedIndex < 0) { HistorySearch.Focus(); return; }
        HistoryList.UpdateLayout();
        if (HistoryList.ItemContainerGenerator.ContainerFromIndex(HistoryList.SelectedIndex) is ListBoxItem item) item.Focus();
    }

    private void RestoreEntryClick(object sender, RoutedEventArgs e)
    {
        HistoryList.SelectedItem = ((Button)sender).Tag;
        RestoreClick(sender, e);
    }
    private void RestoreClick(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is HistoryEntry entry) OpenEntry(entry);
    }
    private void OpenEntry(HistoryEntry entry)
    {
        if (entry.IsDeleted) RestoreDeletedClick(new Button { Tag = entry }, new RoutedEventArgs());
        else ChangeScratch(() => store.OpenNote(entry.Id, Editor.Text));
    }
    private void RestoreDeletedClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not HistoryEntry entry) return;
        try { store.RestoreDeletedNote(entry.Id); RefreshHistory(); } catch (Exception ex) { statusNotice.Show(ex.Message); }
    }
    private void HistoryContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement host || host.DataContext is not HistoryEntry entry) { e.Handled = true; return; }
        host.ContextMenu.Items.Clear();
        foreach (var item in NoteMenu(entry)) host.ContextMenu.Items.Add(item);
    }
    private List<Control> NoteMenu(HistoryEntry entry)
    {
        var items = new List<Control>();
        void Add(string header, RoutedEventHandler click)
        {
            var item = new MenuItem { Header = header, Tag = entry };
            item.Click += click; items.Add(item);
        }
        Add(entry.IsDeleted ? "Restore" : "Open", (_, _) => OpenEntry(entry));
        // Opening an unpinned note already starts an independent scratch.
        if (entry.Pinned && !entry.IsDeleted) Add("Open as new scratch", OpenAsNewScratchClick);
        Add("Copy text", (_, _) =>
        {
            try { Clipboard.SetDataObject(entry.Text, true); statusNotice.Show("Copied"); }
            catch (Exception) { statusNotice.Show("Clipboard is busy. Please try again."); }
        });
        if (entry.IsDeleted) return items;
        if (entry.Pinned) Add("Version history", (_, _) => ShowVersions(entry.Id));
        Add(entry.Pinned ? "Unpin" : "Pin", (_, e) => PinHistoryClick(new Button { Tag = entry }, e));
        items.Add(new Separator());
        Add(entry.Pinned ? "Move to bin…" : "Delete", (_, e) => DeleteClick(new Button { Tag = entry }, e));
        return items;
    }
    private void OpenAsNewScratchClick(object sender, RoutedEventArgs e)
    {
        if ((sender as MenuItem)?.Tag is HistoryEntry entry)
            ChangeScratch(() => store.OpenNote(entry.Id, Editor.Text, asNewScratch: true));
    }
    private void PinHistoryClick(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not HistoryEntry entry) return;
        if (!SaveState()) return;
        try { store.TogglePin(entry.Id); UpdateNoteIndicator("Saved"); RefreshHistory(); }
        catch (Exception ex) { statusNotice.Show(ex.Message); }
    }

    private void DeleteClick(object sender, RoutedEventArgs e)
    {
        var entry = (sender as Button)?.Tag as HistoryEntry ?? HistoryList.SelectedItem as HistoryEntry;
        if (entry == null || entry.IsDeleted) return;
        void Delete()
        {
            if (!SaveState()) return;
            try
            {
                var wasActive = store.State.ActiveNoteId == entry.Id;
                var deleted = store.DeleteNote(entry.Id);
                UpdateNoteIndicator("Saved"); RefreshHistory();
                if (deleted is { Pinned: false }) OfferUndo(deleted, wasActive);
            }
            catch (Exception ex) { statusNotice.Show(ex.Message); }
        }
        if (entry.Pinned) ShowConfirmation("Delete pinned note?", "This note will move to the bin. You can restore it for 30 days before it is automatically deleted.", "Move to bin", Delete, HistoryList);
        else Delete();
    }
    private void OfferUndo(HistoryEntry deleted, bool wasActive)
    {
        // Deletes in quick succession are undone together.
        undoNotes.Add(deleted);
        if (wasActive) undoActiveNoteId = deleted.Id;
        UndoText.Text = Quantity(undoNotes.Count, "note deleted", "notes deleted");
        statusNotice.Show(""); // An older message could cover the Undo button.
        UndoBar.Visibility = Visibility.Visible;
        undoTimer.Stop(); undoTimer.Start();
    }
    private void ForgetDeleted()
    {
        undoTimer.Stop();
        undoNotes.Clear(); undoActiveNoteId = null;
        if (UndoButton.IsKeyboardFocused) HistorySearch.Focus();
        UndoBar.Visibility = Visibility.Collapsed;
    }
    private void UndoDeleteClick(object sender, RoutedEventArgs e)
    {
        if (undoNotes.Count == 0 || !SaveState()) return;
        try
        {
            var missing = undoNotes.Count - store.UndoDelete(undoNotes, undoActiveNoteId);
            ForgetDeleted();
            UpdateNoteIndicator("Saved"); RefreshHistory();
            if (missing > 0) statusNotice.Show($"The history limit left no room for {Quantity(missing, "older note", "older notes")}.", 4);
        }
        catch (Exception ex) { statusNotice.Show(ex.Message); }
    }
    private void ClearClick(object sender, RoutedEventArgs e)
    {
        if (!store.State.History.Any(entry => !entry.Pinned)) return;
        ShowConfirmation("Clear unpinned history?", "Delete all unpinned notes? This cannot be undone. Pinned notes and your current draft will be kept.", "Clear unpinned", () =>
        {
            if (!SaveState()) return;
            try { store.ClearUnpinned(); ForgetDeleted(); UpdateNoteIndicator("Saved"); RefreshHistory(); }
            catch (Exception ex) { statusNotice.Show(ex.Message); }
        }, HistoryMoreButton);
    }
}

// Fills a card with the start of a note, or the part around the first search match, with matches highlighted.
public static class NotePreview
{
    private const int MaxLength = 600;
    public static readonly DependencyProperty EntryProperty = DependencyProperty.RegisterAttached(
        "Entry", typeof(HistoryEntry), typeof(NotePreview), new PropertyMetadata(null, EntryChanged));
    public static void SetEntry(DependencyObject target, HistoryEntry? value) => target.SetValue(EntryProperty, value);
    public static HistoryEntry? GetEntry(DependencyObject target) => (HistoryEntry?)target.GetValue(EntryProperty);

    // Cards show about four short lines, so bring a match further down into view.
    public static string Excerpt(string text, string query)
    {
        var match = query.Length == 0 ? -1 : text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        var start = 0;
        if (match > 60 || (match > 0 && text.Take(match).Count(c => c == '\n') > 2))
        {
            start = Math.Max(match - 30, text.LastIndexOf('\n', match - 1) + 1);
            if (start > 0 && char.IsLowSurrogate(text[start])) start--;
        }
        var length = Math.Min(Math.Max(MaxLength, match - start + query.Length), text.Length - start);
        if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1])) length--;
        return (start > 0 ? "…" : "") + text.Substring(start, length);
    }
    private static void EntryChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not TextBlock block) return;
        block.Inlines.Clear();
        if (e.NewValue is not HistoryEntry entry) return;
        var query = entry.Match;
        var text = Excerpt(entry.DisplayText, query);
        var position = 0;
        while (query.Length > 0 && text.IndexOf(query, position, StringComparison.OrdinalIgnoreCase) is var match && match >= 0)
        {
            if (match > position) block.Inlines.Add(new Run(text.Substring(position, match - position)));
            var hit = new Run(text.Substring(match, query.Length)) { FontWeight = FontWeights.SemiBold };
            hit.SetResourceReference(TextElement.BackgroundProperty, "BannerPaper");
            hit.SetResourceReference(TextElement.ForegroundProperty, "BannerInk");
            block.Inlines.Add(hit);
            position = match + query.Length;
        }
        block.Inlines.Add(new Run(text.Substring(position)));
    }
}
