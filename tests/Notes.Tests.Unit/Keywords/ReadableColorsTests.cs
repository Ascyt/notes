using Notes.Features.Keywords;

namespace Notes.Tests.Unit.Keywords;

/// <summary>What becomes of a color in each theme (docs/administration/keywords.md, Giving an entry keywords).</summary>
public sealed class ReadableColorsTests
{
    [Fact]
    public void One_that_can_be_read_stays_as_it_is()
    {
        Assert.Equal(new KeywordColor(0xC2185B), ReadableColors.Of(new KeywordColor(0xC2185B)).OnLight);
        Assert.Equal(new KeywordColor(0x000000), ReadableColors.Of(new KeywordColor(0x000000)).OnLight);
        Assert.Equal(new KeywordColor(0xFFEB3B), ReadableColors.Of(new KeywordColor(0xFFEB3B)).OnDark);
        Assert.Equal(new KeywordColor(0xFFFFFF), ReadableColors.Of(new KeywordColor(0xFFFFFF)).OnDark);
    }

    [Fact]
    public void Any_other_is_changed_as_little_as_makes_it_readable_and_keeps_its_hue()
    {
        // (Every 17th value of each part: 4096 colors)
        for (int red = 0; red <= 255; red += 17)
            for (int green = 0; green <= 255; green += 17)
                for (int blue = 0; blue <= 255; blue += 17)
                {
                    KeywordColor color = new(red << 16 | green << 8 | blue);
                    (KeywordColor onLight, KeywordColor onDark) = ReadableColors.Of(color);
                    AssertReadable(color, onLight, ReadableColors.LightBackground);
                    AssertReadable(color, onDark, ReadableColors.DarkBackground);
                }
    }

    private static void AssertReadable(KeywordColor color, KeywordColor shown, KeywordColor background)
    {
        double contrast = ReadableColors.Contrast(shown, background);
        Assert.True(contrast >= ReadableColors.LeastContrast, $"{color} is shown as {shown}, with a contrast of {contrast}");
        if (shown == color)
            return;
        Assert.True(contrast < ReadableColors.LeastContrast + 0.25, $"{color} is shown as {shown}, with a contrast of {contrast}");
        // (Rounded to bytes, the hue of a color with little of it is less exact)
        if (Range(color) > 80 && Range(shown) > 80)
            Assert.True(Math.Abs(Math.IEEERemainder(Hue(color) - Hue(shown), 360)) < 2, $"{color} is shown as {shown}");
        if (Range(color) == 0)
            Assert.Equal(0, Range(shown));
    }

    private static int Range(KeywordColor color)
    {
        System.Drawing.Color drawn = System.Drawing.Color.FromArgb(color.Rgb);
        return Math.Max(drawn.R, Math.Max(drawn.G, drawn.B)) - Math.Min(drawn.R, Math.Min(drawn.G, drawn.B));
    }

    private static double Hue(KeywordColor color) => System.Drawing.Color.FromArgb(color.Rgb).GetHue();
}
