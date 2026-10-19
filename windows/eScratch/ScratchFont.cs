using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace eScratch;

public sealed class ScratchFont
{
    public string Source { get; }
    public string Name { get; }
    private readonly Lazy<string> chineseSample;
    private readonly Lazy<bool> supportsChinese;
    private readonly Lazy<bool> supportsLatin;
    public bool SupportsChinese => supportsChinese.Value;
    public bool IsLatinFont => supportsLatin.Value && !SupportsChinese;
    public string ChineseSample => chineseSample.Value;
    public static bool IsTextFont(FontFamily family)
    {
        // The default is a fallback chain rather than a single physical face.
        if (family.Source == "Cascadia Code, Consolas") return true;
        try
        {
            var face = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            if (!face.TryGetGlyphTypeface(out var glyph) || glyph.Symbol) return false;
            // Inspect actual character coverage; fallback rendering would make
            // icon fonts appear to support ordinary text. Allow all scripts.
            return glyph.CharacterToGlyphMap.Keys
                .Where(code => code >= 0 && code <= 0x10ffff && (code < 0xd800 || code > 0xdfff))
                .Select(code => char.ConvertFromUtf32(code))
                .Where(text => char.IsLetter(text, 0)).Take(16).Count() == 16;
        }
        catch (Exception) { return false; }
    }
    public ScratchFont(FontFamily family, string? displayName = null)
    {
        Source = family.Source;
        Name = displayName ?? family.FamilyNames.Where(n => n.Key.IetfLanguageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Key.IetfLanguageTag.Equals("zh-CN", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Select(n => n.Value).FirstOrDefault() ?? Source;
        // Inspect only fonts whose rows are displayed, and do not mistake system
        // fallback glyphs for the selected font's own Chinese character support.
        supportsChinese = new Lazy<bool>(() =>
        {
            try
            {
                var face = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                return face.TryGetGlyphTypeface(out var glyph) && "中文字体".All(c => glyph.CharacterToGlyphMap.ContainsKey(c));
            }
            catch (Exception) { return false; }
        });
        supportsLatin = new Lazy<bool>(() =>
        {
            if (Source == "Cascadia Code, Consolas") return true;
            try
            {
                var face = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                return face.TryGetGlyphTypeface(out var glyph) && "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz".All(c => glyph.CharacterToGlyphMap.ContainsKey(c));
            }
            catch (Exception) { return false; }
        });
        chineseSample = new Lazy<string>(() =>
        {
            if (Name.Any(c => (c >= '\u3400' && c <= '\u9fff') || (c >= '\uf900' && c <= '\ufaff'))) return "";
            return SupportsChinese ? "中文字体" : "";
        });
    }
    public override string ToString() => Name;
}
