using System.Windows.Media;

namespace eScratch;

public static class ScratchFontFallback
{
    public static FontFamily Create(string primary, string fallback, string latinFallback = "")
    {
        var useLatin = !string.IsNullOrWhiteSpace(latinFallback) && latinFallback != primary;
        if (string.IsNullOrWhiteSpace(fallback) && !useLatin) return new FontFamily(primary);
        var family = new FontFamily();
        if (useLatin) family.FamilyMaps.Add(new FontFamilyMap
        {
            Unicode = "0000-024F,1E00-1EFF,2C60-2C7F,A720-A7FF,AB30-AB6F,10780-107BF,1DF00-1DFFF",
            Target = primary + ", " + latinFallback
        });
        if (!string.IsNullOrWhiteSpace(fallback))
        family.FamilyMaps.Add(new FontFamilyMap
        {
            Unicode = "2E80-2FFF,3000-303F,3100-312F,31A0-31BF,31C0-31EF,3400-4DBF,4E00-9FFF,F900-FAFF,FE10-FE1F,FE30-FE4F,FF00-FFEF,20000-2FFFF,30000-3FFFF",
            Target = primary + ", " + fallback
        });
        // Other scripts keep their existing fallback behavior. A supported
        // Chinese glyph in the primary font also takes priority over fallback.
        family.FamilyMaps.Add(new FontFamilyMap { Target = primary });
        return family;
    }
}
