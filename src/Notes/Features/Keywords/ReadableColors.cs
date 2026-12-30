namespace Notes.Features.Keywords;

/// <summary>
/// A color someone chose, as each theme shows it: lighter or darker where it couldn't be read otherwise, with the same hue
/// (docs/administration/keywords.md, Giving an entry keywords).
/// </summary>
/// <param name="OnLight">For the light theme.</param>
/// <param name="OnDark">For the dark ones: on the black of midnight, what can be read on dark gray is only easier to read.</param>
public sealed record ReadableColors(KeywordColor OnLight, KeywordColor OnDark)
{
    /// <summary>
    /// The style of what has the class <c>reference-colored</c>: one for each theme, as the page may change its theme (markdown.scss takes the
    /// one that counts).
    /// </summary>
    public string Style => $"--on-light:{OnLight};--on-dark:{OnDark}";

    /// <summary>The contrast that WCAG 2 asks for between a text and what is behind it.</summary>
    public const double LeastContrast = 4.5;

    // What text is on that comes closest to it: the background of code and of the heads of tables (Bootstrap's tertiary one)
    public static KeywordColor LightBackground { get; } = new(0xF8F9FA);
    public static KeywordColor DarkBackground { get; } = new(0x2B3035);

    public static ReadableColors Of(KeywordColor color)
        => new(Readable(color, LightBackground, towards: 0), Readable(color, DarkBackground, towards: 1));

    /// <summary>The color, with as little of its lightness changed as makes it readable.</summary>
    /// <param name="towards">The lightness that is readable in any case: 0 (black) or 1 (white).</param>
    private static KeywordColor Readable(KeywordColor color, KeywordColor background, double towards)
    {
        if (Contrast(color, background) >= LeastContrast)
            return color;
        (double hue, double saturation, double from) = ToHsl(color);
        // Halved until the lightness is as exact as a byte: always one that isn't readable, and one that is
        (double unreadable, double readable) = (from, towards);
        while (Math.Abs(readable - unreadable) > 1 / 512d)
        {
            double between = (readable + unreadable) / 2;
            if (Contrast(FromHsl(hue, saturation, between), background) >= LeastContrast)
                readable = between;
            else
                unreadable = between;
        }
        return FromHsl(hue, saturation, readable);
    }

    /// <summary>From 1 (the same) to 21 (black and white).</summary>
    public static double Contrast(KeywordColor one, KeywordColor other)
    {
        (double a, double b) = (Luminance(one), Luminance(other));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(KeywordColor color)
    {
        (double red, double green, double blue) = Parts(color);
        return 0.2126 * Linear(red) + 0.7152 * Linear(green) + 0.0722 * Linear(blue);

        static double Linear(double part) => part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    /// <summary>Red, green and blue, each from 0 to 1.</summary>
    private static (double Red, double Green, double Blue) Parts(KeywordColor color)
        => ((color.Rgb >> 16 & 0xFF) / 255d, (color.Rgb >> 8 & 0xFF) / 255d, (color.Rgb & 0xFF) / 255d);

    /// <summary>The hue from 0 to 6, saturation and lightness from 0 to 1.</summary>
    private static (double Hue, double Saturation, double Lightness) ToHsl(KeywordColor color)
    {
        (double red, double green, double blue) = Parts(color);
        double most = Math.Max(red, Math.Max(green, blue)), least = Math.Min(red, Math.Min(green, blue));
        double range = most - least, lightness = (most + least) / 2;
        if (range == 0)
            return (0, 0, lightness);
        double hue = most == red ? (green - blue) / range + (green < blue ? 6 : 0) : most == green ? (blue - red) / range + 2 : (red - green) / range + 4;
        return (hue, range / (1 - Math.Abs(2 * lightness - 1)), lightness);
    }

    private static KeywordColor FromHsl(double hue, double saturation, double lightness)
    {
        double range = saturation * Math.Min(lightness, 1 - lightness);
        return new KeywordColor(Part(0) << 16 | Part(8) << 8 | Part(4));

        // (The formula of CSS Color 4)
        int Part(double offset)
        {
            double place = (offset + hue * 2) % 12;
            return (int)Math.Round((lightness - range * Math.Max(-1, Math.Min(Math.Min(place - 3, 9 - place), 1))) * 255);
        }
    }
}
