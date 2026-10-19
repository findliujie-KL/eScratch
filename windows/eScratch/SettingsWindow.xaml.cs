using System;
using System.Linq;
using System.Globalization;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace eScratch;
public partial class SettingsWindow : UserControl
{
    public event EventHandler? Closed;
    public void Close() { closed = true; feedbackNotice.Dispose(); downloadNotice.Dispose(); download?.Cancel(); Closed?.Invoke(this, EventArgs.Empty); }
    private readonly StateStore store;
    private readonly OcrService ocr;
    private readonly Func<string, bool> registerShortcut;
    private readonly Action changed;
    private CancellationTokenSource? download;
    private bool filtering;
    private bool closed;
    private ScratchFont[] fonts = Array.Empty<ScratchFont>();
    private readonly ScratchFont automaticFallback = new(new FontFamily("Global User Interface"), "Automatic (system)");
    private ScratchFont[] fallbackFonts = Array.Empty<ScratchFont>();
    private bool loadingFontControls;
    private static readonly Lazy<Task<ScratchFont[]>> fontCatalog = new(() => Task.Run(() =>
        new[] { new FontFamily("Cascadia Code, Consolas") }.Concat(Fonts.SystemFontFamilies)
            .Where(ScratchFont.IsTextFont).Select(f => { var font = new ScratchFont(f); _ = font.SupportsChinese; _ = font.IsLatinFont; return font; })
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToArray()));
    public static void PreloadFonts() { _ = fontCatalog.Value; }
    private ScratchFont? FindFont(string name) => fonts.FirstOrDefault(f =>
        string.Equals(f.Name, name, StringComparison.CurrentCultureIgnoreCase) || string.Equals(f.Source, name, StringComparison.CurrentCultureIgnoreCase));
    private ScratchFont? FindFallback(string name) => fallbackFonts.FirstOrDefault(f =>
        string.Equals(f.Name, name, StringComparison.CurrentCultureIgnoreCase) || string.Equals(f.Source, name, StringComparison.CurrentCultureIgnoreCase));
    private string FallbackSource => FindFallback(ChineseFallbackPicker.Text) is ScratchFont font && font != automaticFallback ? font.Source : "";
    private readonly TransientNotice feedbackNotice;
    private readonly TransientNotice downloadNotice;
    public SettingsWindow(StateStore store, OcrService ocr, Func<string, bool> registerShortcut, Action changed)
    {
        this.store = store; this.ocr = ocr; this.registerShortcut = registerShortcut; this.changed = changed;
        InitializeComponent();
        feedbackNotice = new TransientNotice(Feedback);
        downloadNotice = new TransientNotice(DownloadStatus);
        var s = store.State.Settings;
        AlignmentBox.ItemsSource = new[] { "Left", "Center", "Justify" }; AlignmentBox.SelectedItem = s.ScratchAlignment;
        PaperThemeBox.ItemsSource = PaperThemes.Names; PaperThemeBox.SelectedItem = s.PaperTheme;
        TextureSlider.Value = s.TextureIntensity;
        fonts = new[] { new ScratchFont(new FontFamily("Cascadia Code, Consolas")), new ScratchFont(new FontFamily(s.ScratchFontFamily)) };
        FontPicker.ItemsSource = fonts;
        FontPicker.Text = FindFont(s.ScratchFontFamily)?.Name ?? "Cascadia Code, Consolas";
        fallbackFonts = string.IsNullOrEmpty(s.ChineseFallbackFontFamily) ? new[] { automaticFallback }
            : new[] { automaticFallback, new ScratchFont(new FontFamily(s.ChineseFallbackFontFamily)) };
        ChineseFallbackPicker.ItemsSource = fallbackFonts;
        ChineseFallbackPicker.Text = string.IsNullOrEmpty(s.ChineseFallbackFontFamily) ? automaticFallback.Name : fallbackFonts[1].Name;
        CommitFontPreview();
        UpdateLatinFallbackHint();
        FontSizeBox.Text = s.ScratchFontSize.ToString(CultureInfo.CurrentCulture);
        try { LoginBox.IsChecked = LoginStartup.Enabled; } catch (Exception ex) { LoginBox.IsEnabled = false; feedbackNotice.Show("Could not read startup setting: " + ex.Message); }
        OpenNearPointerBox.IsChecked = s.OpenNearPointer; ReopenLastScratchBox.IsChecked = s.ReopenLastScratch; CopyOnHideBox.IsChecked = s.CopyOnHide; WordCountBox.IsChecked = s.ShowWordCount; TopmostBox.IsChecked = s.AlwaysOnTop; LightBox.IsChecked = s.LightTheme; WhitespaceBox.IsChecked = s.ShowWhitespace; JoinOcrLinesBox.IsChecked = s.JoinWrappedOcrLines;
        HistoryLimitBox.Text = s.HistoryLimit.ToString();
        IndentBox.SelectedIndex = s.IndentType == "tab" ? 1 : 0; IndentSizeBox.SelectedIndex = s.IndentSize / 2 - 1;
        ToggleBox.Text = s.Shortcut; NewBox.Text = s.NewShortcut; MarkdownBox.Text = s.MarkdownShortcut;
        VersionText.Text = "eScratch version " + (typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3) ?? "unknown") +
#if NETFRAMEWORK
            " · .NET Framework 4.8";
#else
            " · .NET 10";
#endif
        LanguagePicker.ItemsSource = ocr.Catalog;
        LanguagePicker.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(SearchLanguages));
        RefreshInstalled();
        Closed += (_, _) => download?.Cancel();
        FontPicker.IsEnabled = false;
        ChineseFallbackPicker.IsEnabled = false;
        _ = LoadFontsAsync();
        InitializePages();
    }
    private async Task LoadFontsAsync()
    {
        try
        {
            var catalog = await fontCatalog.Value.ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() =>
            {
                if (closed) return;
                loadingFontControls = true;
                var selected = FindFont(FontPicker.Text)?.Source ?? store.State.Settings.ScratchFontFamily;
                var selectedFallback = FallbackSource;
                fonts = catalog;
                fallbackFonts = new[] { automaticFallback }.Concat(fonts.Where(f => f.SupportsChinese)).ToArray();
                ChineseFallbackPicker.ItemsSource = fallbackFonts;
                ChineseFallbackPicker.Text = fallbackFonts.FirstOrDefault(f => f.Source == selectedFallback)?.Name ?? automaticFallback.Name;
                FontPicker.ItemsSource = fonts;
                FontPicker.Text = FindFont(selected)?.Name ?? "Cascadia Code, Consolas";
                CommitFontPreview();
                UpdateLatinFallbackHint();
                FontPicker.IsEnabled = true;
                ChineseFallbackPicker.IsEnabled = true;
                loadingFontControls = false;
                FontLoadingText.Visibility = Visibility.Collapsed;
            });
        }
        catch (Exception)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (closed) return;
                FontLoadingText.Text = "The full font list could not be loaded. Your current font is available.";
                FontPicker.IsEnabled = true;
                ChineseFallbackPicker.IsEnabled = true;
                loadingFontControls = false;
            });
        }
    }
    private void RecordShortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (Keyboard.Modifiers == ModifierKeys.None) { feedbackNotice.Show("Include Ctrl, Alt, Shift or Windows in a shortcut."); return; }
        try
        {
            var box = (TextBox)sender;
            box.Text = new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(key, Keyboard.Modifiers))!;
            feedbackNotice.Show(""); SaveClick(sender, e);
            box.Text = box == ToggleBox ? store.State.Settings.Shortcut : box == NewBox ? store.State.Settings.NewShortcut : store.State.Settings.MarkdownShortcut;
        }
        catch (Exception) { feedbackNotice.Show("That key combination cannot be used."); }
    }
    private void ResetFontClick(object sender, RoutedEventArgs e)
    {
        FontPicker.Text = "Cascadia Code, Consolas";
        ChineseFallbackPicker.Text = automaticFallback.Name;
        FontSizeBox.Text = "14"; FontPicker.IsDropDownOpen = false;
        CommitFontPreview();
        SaveClick(sender, e);
    }
    private void FontSelectionCommitted(object? sender, EventArgs e) { CommitFontPreview(); SaveClick(this, new RoutedEventArgs()); }
    private void FontPickerLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is ComboBox picker && !picker.IsKeyboardFocusWithin && !picker.IsDropDownOpen) { CommitFontPreview(); SaveClick(sender, e); }
    }
    private void FontPickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ((ComboBox)sender).IsDropDownOpen = false; CommitFontPreview(); SaveClick(sender, e); e.Handled = true;
    }
    private void CommitFontPreview()
    {
        var font = FindFont(FontPicker.Text);
        if (font != null) FontPicker.FontFamily = new FontFamily(font.Source);
        var fallback = FindFallback(ChineseFallbackPicker.Text);
        if (fallback != null) ChineseFallbackPicker.FontFamily = new FontFamily(fallback.Source);
    }
    private void UpdateLatinFallbackHint()
    {
        var name = FindFont(store.State.Settings.LastLatinFontFamily)?.Name ?? store.State.Settings.LastLatinFontFamily;
        LatinFallbackHint.Text = "English fallback: " + name + " (last Latin font). Used only for missing characters.";
    }
    private void RestoreDefaultsClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is not MainWindow window) return;
        window.ShowConfirmation("Restore defaults?",
            "Turn off Start with Windows and copy-on-hide, then reset shortcuts, font, theme, indentation, OCR selection to English, and the history limit to 10. Pinned entries and the newest 10 unpinned entries will remain. Your current draft and downloaded OCR languages will be kept.",
            "Restore defaults", RestoreDefaults, RestoreDefaultsButton);
    }
    private void RestoreDefaults()
    {
        try
        {
            if (!store.RestoreDefaults(registerShortcut)) { feedbackNotice.Show("The default shortcut is in use by another app. Close that app and retry. No settings were changed."); return; }
            LoginStartup.SetEnabled(false);
            changed(); Close();
        }
        catch (Exception ex) { feedbackNotice.Show("Could not restore defaults: " + ex.Message); }
    }
    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (!pagesReady || closed || loadingFontControls) return;
        if (FindFont(FontPicker.Text) == null) { feedbackNotice.Show("Choose an installed font from the list."); return; }
        if (FindFallback(ChineseFallbackPicker.Text) == null) { feedbackNotice.Show("Choose a Chinese fallback font from the list, or Automatic (system)."); return; }
        if (!double.TryParse(FontSizeBox.Text, out var fontSize) || double.IsNaN(fontSize) || fontSize < 8 || fontSize > 48) { feedbackNotice.Show("Enter a font size between 8 and 48."); return; }
        if (!int.TryParse(HistoryLimitBox.Text, out var limit) || limit < 1 || limit > 1000) { feedbackNotice.Show("Enter a history limit between 1 and 1000."); return; }
        try
        {
            var shortcuts = new[] { ToggleBox.Text, NewBox.Text, MarkdownBox.Text }.Select(Hotkey.Parse).ToArray();
            if (shortcuts[2].Key == Key.V && shortcuts[2].Modifiers == ModifierKeys.Control) { feedbackNotice.Show("Ctrl+V is reserved for normal Paste."); return; }
            if (shortcuts.Select(k => (k.Key, k.Modifiers)).Distinct().Count() != 3) { feedbackNotice.Show("Choose different shortcuts for each action."); return; }
        }
        catch { feedbackNotice.Show("Record a valid shortcut in each field."); return; }
        if (limit < store.State.History.Count(entry => !entry.Pinned))
        {
            if (Window.GetWindow(this) is MainWindow window)
                window.ShowConfirmation("Reduce history?", $"Keep pinned entries and the newest {limit} unpinned entries? Older unpinned entries will be removed.", "Reduce history", () => SaveSettings(limit), HistoryLimitBox);
            return;
        }
        SaveSettings(limit);
    }
    private void SaveSettings(int limit)
    {
        var previousShortcut = store.State.Settings.Shortcut;
        if (ToggleBox.Text != previousShortcut && !registerShortcut(ToggleBox.Text)) { ToggleBox.Text = previousShortcut; feedbackNotice.Show("That global shortcut is already in use. Please choose another."); return; }
var s = store.State.Settings;
        s.PaperTheme = PaperThemeBox.SelectedItem as string ?? "Book paper"; s.TextureIntensity = TextureSlider.Value;
        s.ScratchAlignment = AlignmentBox.SelectedItem as string ?? "Justify";
        var selectedFont = FindFont(FontPicker.Text)!;
        if (selectedFont.IsLatinFont) s.LastLatinFontFamily = selectedFont.Source;
        else if (FindFont(s.ScratchFontFamily) is ScratchFont previousFont && previousFont.IsLatinFont) s.LastLatinFontFamily = previousFont.Source;
        s.ScratchFontFamily = selectedFont.Source; s.ScratchFontSize = double.Parse(FontSizeBox.Text, CultureInfo.CurrentCulture);
        s.ChineseFallbackFontFamily = FallbackSource;
        s.Shortcut = ToggleBox.Text; s.NewShortcut = NewBox.Text; s.MarkdownShortcut = MarkdownBox.Text;
        s.OpenNearPointer = OpenNearPointerBox.IsChecked == true; s.ReopenLastScratch = ReopenLastScratchBox.IsChecked == true; s.CopyOnHide = CopyOnHideBox.IsChecked == true; s.ShowWordCount = WordCountBox.IsChecked == true; s.AlwaysOnTop = TopmostBox.IsChecked == true; s.LightTheme = LightBox.IsChecked == true; s.ShowWhitespace = WhitespaceBox.IsChecked == true; s.JoinWrappedOcrLines = JoinOcrLinesBox.IsChecked == true;
        s.HistoryLimit = limit; s.IndentType = IndentBox.SelectedIndex == 1 ? "tab" : "space"; s.IndentSize = (IndentSizeBox.SelectedIndex + 1) * 2;
        try { if (LoginBox.IsEnabled && (LoginBox.IsChecked == true) != LoginStartup.Enabled) LoginStartup.SetEnabled(LoginBox.IsChecked == true); store.Save(); UpdateLatinFallbackHint(); changed(); } catch (Exception ex) { feedbackNotice.Show("Could not save: " + ex.Message); }
    }
    private void SearchLanguages(object sender, TextChangedEventArgs e)
    {
        if (filtering || e.OriginalSource is not TextBox textBox) return;
        if (LanguagePicker.SelectedItem is OcrLanguage selected && textBox.Text == selected.ToString()) return;
        filtering = true;
        var text = textBox.Text; var position = textBox.CaretIndex;
        LanguagePicker.SelectedItem = null;
        LanguagePicker.ItemsSource = ocr.Catalog.Where(l => l.ToString().IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        LanguagePicker.IsDropDownOpen = true;
        textBox.Text = text; textBox.CaretIndex = position;
        filtering = false;
    }
    private void RefreshInstalled()
    {
        InstalledLanguages.Children.Clear();
        store.State.Settings.OcrLanguages = store.State.Settings.OcrLanguages.Where(c => ocr.Catalog.Any(l => l.Code == c) && ocr.Installed(c)).Distinct().ToList();
        if (store.State.Settings.OcrLanguages.Count == 0) store.State.Settings.OcrLanguages.Add("eng");
        var priority = store.State.Settings.OcrLanguages;
        var installed = ocr.Catalog.Where(l => ocr.Installed(l.Code)).ToList();
        foreach (var language in priority.Select(c => installed.First(l => l.Code == c)).Concat(installed.Where(l => !priority.Contains(l.Code))))
        {
            var row = new DockPanel();
            if (language.Code != "eng")
            {
                var remove = new Button { Content = "Remove", FontSize = 12 };
                DockPanel.SetDock(remove, Dock.Right);
                remove.Click += (_, _) =>
                {
                    try { ocr.Remove(language.Code); store.State.Settings.OcrLanguages.Remove(language.Code); RefreshInstalled(); store.Save(); }
                    catch (Exception ex) { downloadNotice.Show(ex.Message); }
                };
                row.Children.Add(remove);
            }
            var position = priority.IndexOf(language.Code);
            if (position >= 0)
            {
                foreach (var direction in new[] { 1, -1 })
                {
                    var move = new Button { Content = direction < 0 ? "↑" : "↓", Width = 25, Padding = new Thickness(0),
                        ToolTip = direction < 0 ? "Higher OCR priority" : "Lower OCR priority",
                        IsEnabled = direction < 0 ? position > 0 : position < priority.Count - 1 };
                    DockPanel.SetDock(move, Dock.Right);
                    move.Click += (_, _) =>
                    {
                        var other = position + direction;
                        (priority[position], priority[other]) = (priority[other], priority[position]);
                        try { store.Save(); RefreshInstalled(); }
                        catch (Exception ex) { (priority[position], priority[other]) = (priority[other], priority[position]); downloadNotice.Show(ex.Message); }
                    };
                    row.Children.Add(move);
                }
            }
            var check = new CheckBox { Content = position >= 0 ? $"{position + 1}. {language.Name}" : language.Name,
                IsChecked = position >= 0, VerticalAlignment = VerticalAlignment.Center };
            check.Click += (_, _) =>
            {
                var selected = store.State.Settings.OcrLanguages;
                if (check.IsChecked == true) { if (!selected.Contains(language.Code)) selected.Add(language.Code); }
                else if (selected.Count == 1) { check.IsChecked = true; downloadNotice.Show("Keep at least one OCR language selected."); return; }
                else selected.Remove(language.Code);
                try { store.Save(); RefreshInstalled(); } catch (Exception ex) { downloadNotice.Show(ex.Message); }
            };
            row.Children.Add(check); InstalledLanguages.Children.Add(row);
        }
    }
    private async void DownloadClick(object sender, RoutedEventArgs e)
    {
        if (LanguagePicker.SelectedItem is not OcrLanguage language) { downloadNotice.Show("Search and select a language from the list first."); return; }
        if (ocr.Installed(language.Code)) { downloadNotice.Show("That language is already installed."); return; }
        download = new CancellationTokenSource();
        DownloadButton.IsEnabled = false; LanguagePicker.IsEnabled = false; CancelDownloadButton.IsEnabled = true;
        try
        {
            await ocr.DownloadAsync(language.Code, new Progress<string>(s => downloadNotice.Show(s, persistent: true)), download.Token);
            RefreshInstalled(); downloadNotice.Show($"{language.Name} installed. Select its checkbox to use it.");
        }
        catch (OperationCanceledException) { downloadNotice.Show("Download canceled."); }
        catch (Exception ex) { downloadNotice.Show("Download failed. You can retry. " + ex.Message); }
        finally { download.Dispose(); download = null; DownloadButton.IsEnabled = true; LanguagePicker.IsEnabled = true; CancelDownloadButton.IsEnabled = false; }
    }
    private void CancelDownloadClick(object sender, RoutedEventArgs e) => download?.Cancel();
}

