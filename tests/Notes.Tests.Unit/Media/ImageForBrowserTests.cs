using ImageMagick;
using Notes.Features.ImageConversion;
using Notes.Features.Media;

namespace Notes.Tests.Unit.Media;

/// <summary>Images the browser can't show, converted into ones it can.</summary>
public sealed class ImageForBrowserTests
{
    private static byte[] ImageOf(MagickFormat format, MagickColor color, uint width = 64, uint height = 48)
    {
        using MagickImage image = new(color, width, height) { Format = format };
        return image.ToByteArray();
    }

    [Theory]
    [InlineData("a.heic")]
    [InlineData("a.HEIF")]
    [InlineData("a.cr2")]
    [InlineData("a.tiff")]
    [InlineData("a.psd")]
    public void Images_the_browser_cant_show_are_shown_converted(string name)
    {
        Assert.Equal(MediaKind.Image, MediaTypes.KindOf(name));
        Assert.False(MediaTypes.TryGet(name, out _, out _)); // never sent as they are
    }

    [Theory]
    [InlineData("a.png")]
    [InlineData("a.jpg")]
    [InlineData("a.webp")]
    [InlineData("a.svg")] // read as SVG, it could reach other files and addresses
    [InlineData("a.md")]
    public void Everything_else_is_not_converted(string name)
        => Assert.False(ConvertedImageFormats.TryGet(name, out _));

    [Theory]
    [InlineData(MagickFormat.Tiff)]
    [InlineData(MagickFormat.Psd)]
    [InlineData(MagickFormat.Jxl)]
    [InlineData(MagickFormat.Jp2)]
    public async Task An_opaque_image_becomes_a_jpeg_of_the_same_size(MagickFormat format)
    {
        ConvertedImage converted = await ConvertAsync(ImageOf(format, MagickColors.Red), format);

        Assert.Equal("image/jpeg", converted.ContentType);
        using MagickImage result = new(converted.Contents);
        Assert.Equal(MagickFormat.Jpeg, result.Format);
        Assert.Equal((64u, 48u), (result.Width, result.Height));
    }

    [Fact]
    public async Task A_transparent_image_becomes_a_png()
    {
        ConvertedImage converted = await ConvertAsync(ImageOf(MagickFormat.Tiff, MagickColors.Transparent), MagickFormat.Tiff);

        Assert.Equal("image/png", converted.ContentType);
        using MagickImage result = new(converted.Contents);
        Assert.Equal(MagickFormat.Png, result.Format);
    }

    [Fact]
    public async Task Contents_are_read_as_the_format_of_the_name_not_as_what_they_claim()
    {
        // A PNG named .tiff isn't read as PNG (nor would anything else, such as a script for ImageMagick)
        byte[] png = ImageOf(MagickFormat.Png, MagickColors.Red);

        _ = await Assert.ThrowsAnyAsync<MagickException>(() => ConvertAsync(png, MagickFormat.Tiff));
    }

    [Fact]
    public Task Contents_that_are_no_image_cant_be_converted()
        => Assert.ThrowsAnyAsync<MagickException>(() => ConvertAsync("not an image"u8.ToArray(), MagickFormat.Heic));

    [Fact]
    public async Task An_image_with_more_pixels_than_the_limit_is_refused_however_small_its_file()
    {
        byte[] psd = ImageOf(MagickFormat.Psd, MagickColors.Red, 900, 900);
        byte[] tiff = ImageOf(MagickFormat.Tiff, MagickColors.Red, 900, 900);
        // (The limit is one of the whole process: high enough for the small images of the other tests)
        ImageForBrowser.LimitPixels(500_000);
        try
        {
            _ = await Assert.ThrowsAnyAsync<MagickException>(() => ConvertAsync(psd, MagickFormat.Psd));
            _ = await Assert.ThrowsAnyAsync<MagickException>(() => ConvertAsync(tiff, MagickFormat.Tiff));
            _ = await Assert.ThrowsAnyAsync<MagickException>(() => ImageForBrowser.ThumbnailAsync(() => psd, _ => MagickFormat.Psd,
                TestContext.Current.CancellationToken));

            ImageForBrowser.LimitPixels(1_000_000);
            Assert.Equal("image/jpeg", (await ConvertAsync(psd, MagickFormat.Psd)).ContentType);
        }
        finally
        {
            ImageForBrowser.LimitPixels(new Notes.Features.Helpers.LimitsConfig().MaxConvertedImagePixels);
        }
    }

    private static async Task<ConvertedImage> ConvertAsync(byte[] contents, MagickFormat format)
        => (await ImageForBrowser.ConvertAsync(() => contents, format, TestContext.Current.CancellationToken)).Image;
}
