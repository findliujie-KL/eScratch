using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace eScratch;

public partial class MainWindow
{
    private sealed record BackupChoice(string File, string Label);
    private string? versionNoteId;
    private void RecoveryBackClick(object sender, RoutedEventArgs e)
    {
        RecoveryPanel.Visibility = Visibility.Collapsed;
        RecoveryList.ItemsSource = null;
        RecoveryPreview.Clear();
        Toolbar.IsEnabled = true;
        if (HistoryPanel.Visibility == Visibility.Visible) HistorySearch.Focus();
        else if (settingsWindow == null) Editor.Focus();
    }
    private void ShowRecovery(string title, string hint, bool conflict = false)
    {
        versionNoteId = null;
        RecoveryTitle.Text = title;
        RecoveryHint.Text = hint;
        RecoveryMessage.Text = "";
        RecoveryList.ItemsSource = null;
        RecoveryPreview.Clear();
        TransferActions.Visibility = Visibility.Visible;
        MergeButton.Visibility = conflict ? Visibility.Visible : Visibility.Collapsed;
        RecoveryBrowser.Visibility = ImportButton.Visibility = RecoverButton.Visibility = conflict ? Visibility.Collapsed : Visibility.Visible;
        RecoverButton.IsEnabled = false;
        RecoveryPanel.Visibility = Visibility.Visible;
        Toolbar.IsEnabled = false;
        if (conflict) MergeButton.Focus(); else RecoveryList.Focus();
    }
    private void ShowConflict()
    {
        ShowRecovery("Notes changed in another window",
            "Saving paused to protect the newer notes. Keep your current text as a pinned copy and load the latest saved notes, or export your work first.", true);
    }
    private void ResolveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            store.ResolveConflict(Editor.Text);
            ForgetDeleted();
            saveTimer.Stop();
            RecoveryBackClick(sender, e);
            BackClick(sender, e);
            Editor.Text = store.State.Draft;
            saveTimer.Stop();
            ApplySettings();
            hotkey?.Register(store.State.Settings.Shortcut);
            UpdateNoteIndicator("Saved");
            RefreshHistory();
            statusNotice.Show("Loaded latest notes");
        }
        catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
    }
    private void BackupsClick(object sender, RoutedEventArgs e)
    {
        if (saveTimer.IsEnabled && !SaveState()) return;
        ShowRecovery("Backups & transfer",
            "Keep the previous save and 14 hourly snapshots on this PC. Import adds missing notes without replacing existing ones. Extra history entries and separate drafts are pinned.");
        RecoverButton.Content = "Import from backup";
        try
        {
            var files = Directory.Exists(store.BackupFolder)
                ? Directory.GetFiles(store.BackupFolder, "*.json").Where(f => Path.GetFileName(f) == "previous.json" || Path.GetFileName(f).StartsWith("snapshot-"))
                    .OrderByDescending(File.GetLastWriteTimeUtc).Select(f => new BackupChoice(f, (Path.GetFileName(f) == "previous.json" ? "Previous save · " : "") + File.GetLastWriteTime(f).ToString("g"))).ToArray()
                : Array.Empty<BackupChoice>();
            RecoveryList.ItemsSource = files;
            RecoveryList.SelectedIndex = 0;
            if (files.Length == 0) RecoveryMessage.Text = "Backups appear here after you make changes.";
        }
        catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
    }
    private void ActiveVersionsClick(object sender, RoutedEventArgs e)
    {
        if (store.State.ActiveNoteId is string id) ShowVersions(id);
    }
    private void ShowVersions(string id)
    {
        if (!SaveState()) return;
        var note = store.State.History.FirstOrDefault(n => n.Id == id && n.Pinned);
        if (note == null) return;
        ShowRecovery("Version history", "Select an earlier version to preview it. Restoring keeps the current text in version history.");
        versionNoteId = id;
        TransferActions.Visibility = Visibility.Collapsed;
        RecoverButton.Content = "Restore version";
        RecoveryList.ItemsSource = note.Versions;
        RecoveryList.SelectedIndex = 0;
        if (note.Versions.Count == 0) RecoveryMessage.Text = "Earlier versions will appear here when you edit this note.";
    }
    private void RecoverySelected(object sender, SelectionChangedEventArgs e)
    {
        if (RecoveryPreview == null) return;
        RecoverButton.IsEnabled = false;
        RecoveryMessage.Text = "";
        try
        {
            if (RecoveryList.SelectedItem is NoteVersion version)
                RecoveryPreview.Text = string.IsNullOrEmpty(version.Text) ? "Empty note" : version.Text;
            else if (RecoveryList.SelectedItem is BackupChoice backup)
            {
                var saved = System.Text.Json.JsonSerializer.Deserialize<AppState>(File.ReadAllText(backup.File), StateStore.JsonOptions)
                    ?? throw new InvalidDataException("Unreadable backup.");
                RecoveryPreview.Text = "Draft\n" + saved.Draft + "\n\n" + string.Join("\n\n", saved.History.Select(n => (n.Pinned ? "Pinned · " : "") + n.Date + "\n" + n.DisplayText));
            }
            else return;
            RecoveryPreview.ScrollToHome();
            RecoverButton.IsEnabled = true;
        }
        catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
    }
    private void RecoverClick(object sender, RoutedEventArgs e)
    {
        if (RecoveryList.SelectedItem is BackupChoice backup) { ImportFile(backup.File); return; }
        if (versionNoteId is not string id || RecoveryList.SelectedItem is not NoteVersion version) return;
        ShowConfirmation("Restore this version?", "Your current text will remain available in version history.", "Restore", () =>
        {
            try
            {
                store.RestoreVersion(id, version);
                if (store.State.ActiveNoteId == id)
                {
                    Editor.Text = store.State.Draft;
                    saveTimer.Stop();
                    UpdateNoteIndicator("Saved");
                }
                RefreshHistory();
                RecoveryBackClick(this, e);
            }
            catch (ProfileChangedException) { ShowConflict(); }
            catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
        }, RecoverButton);
    }
    private void ExportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "eScratch notes (*.json)|*.json", FileName = "eScratch-notes-" + DateTime.Now.ToString("yyyy-MM-dd") + ".json" };
        if (dialog.ShowDialog(this) != true) return;
        try { store.ExportNotes(dialog.FileName, Editor.Text); RecoveryMessage.Text = "Exported saved notes, versions and current draft."; }
        catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
    }
    private void ImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "eScratch notes (*.json)|*.json" };
        if (dialog.ShowDialog(this) == true) ImportFile(dialog.FileName);
    }
    private void ImportFile(string file)
    {
        try
        {
            var count = store.ImportNotes(file);
            RefreshHistory();
            RecoveryMessage.Text = count == 0 ? "No new notes to import." : $"Added {count} note(s). Existing notes were kept.";
        }
        catch (ProfileChangedException) { ShowConflict(); }
        catch (Exception ex) { RecoveryMessage.Text = ex.Message; }
    }
}
