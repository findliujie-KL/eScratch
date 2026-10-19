using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using eScratch;

internal static class FontFallbackChecks
{
    public static void Run(Action<bool, string> check)
    {
        string FontFile(FontFamily family, char character, bool bold = false)
        {
            var editor = new TextEditor { FontFamily = family, FontSize = 18 };
            if (bold)
            {
                var markdown = new MarkdownEditor(editor); markdown.SetEnabled(true);
                editor.Text = "**A" + character + "**";
            }
            else editor.Text = "A" + character;
            var host = new System.Windows.Controls.Grid(); host.Children.Add(editor);
            host.Measure(new Size(400, 120)); host.Arrange(new Rect(0, 0, 400, 120)); host.UpdateLayout();
            editor.TextArea.TextView.EnsureVisualLines();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(400, 120, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(host);
            var runs = editor.TextArea.TextView.VisualLines.SelectMany(l => l.TextLines)
                .SelectMany(l => l.GetIndexedGlyphRuns()).ToArray();
            var run = runs.Select(g => g.GlyphRun).FirstOrDefault(g => g.Characters.Contains(character));
            if (run == null) throw new Exception("Missing glyph run for " + character + ": " + string.Join(";", runs.Select(g => g.TextSourceCharacterIndex + "/" + g.TextSourceLength + "/" + new string(g.GlyphRun.Characters.ToArray()) + "/" + g.GlyphRun.GlyphTypeface.FontUri)));
            return run.GlyphTypeface.FontUri.ToString();
        }
        var automatic = ScratchFontFallback.Create("Arial", "");
        check(automatic.Source == "Arial", "Automatic Chinese fallback preserves the original font family");
        var fallback = ScratchFontFallback.Create("Arial", "SimSun");
        check(FontFile(fallback, '中') == FontFile(new FontFamily("SimSun"), '中'), "Missing Chinese glyphs render with the selected fallback font");
        check(FontFile(fallback, 'A') == FontFile(new FontFamily("Arial"), 'A'), "Chinese fallback leaves Latin letters in the scratch font");
        check(FontFile(fallback, '中', true) == FontFile(new FontFamily("SimSun"), '中', true), "Formatted bold Chinese also uses the selected fallback");
        var supported = ScratchFontFallback.Create("Microsoft YaHei", "SimSun");
        check(FontFile(supported, '中') == FontFile(new FontFamily("Microsoft YaHei"), '中'), "Chinese glyphs already supported by the scratch font retain priority");
        check(FontFile(fallback, 'ع') == FontFile(new FontFamily("Arial"), 'ع'), "Chinese fallback preserves existing behavior for Arabic");
        check(!string.IsNullOrEmpty(FontFile(ScratchFontFallback.Create("Arial", "Missing eScratch test font"), '中')), "Unavailable fallback fonts still permit system fallback rendering");
        var latinFallback = ScratchFontFallback.Create("Missing eScratch primary font", "SimSun", "Cambria");
        check(FontFile(latinFallback, 'A') == FontFile(new FontFamily("Cambria"), 'A'), "Missing Latin letters use the remembered Latin font");
        check(FontFile(latinFallback, 'A', true) == FontFile(new FontFamily("Cambria"), 'A', true), "Remembered Latin fallback also supplies bold glyphs");
        check(FontFile(latinFallback, '中') == FontFile(new FontFamily("SimSun"), '中'), "Latin and Chinese fallbacks operate independently");
        check(FontFile(ScratchFontFallback.Create("Arial", "SimSun", "Cambria"), 'A') == FontFile(new FontFamily("Arial"), 'A'), "Supported English letters keep the primary scratch font");
        check(FontFile(ScratchFontFallback.Create("Microsoft YaHei", "", "Cambria"), 'A') == FontFile(new FontFamily("Microsoft YaHei"), 'A'), "English glyphs present in a Chinese scratch font retain priority");
        check(new ScratchFont(new FontFamily("Arial")).IsLatinFont && !new ScratchFont(new FontFamily("Microsoft YaHei")).IsLatinFont,
            "Chinese-capable fonts do not replace the remembered Latin choice");
    }
}
