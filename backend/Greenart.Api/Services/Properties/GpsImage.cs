using Greenart.Api.Models;
using SkiaSharp;

namespace Greenart.Api.Services.Properties;

internal static class GpsImage
{
    // Expo processes orientation before writing the JPEG. Reject unnormalized EXIF
    // rather than stripping the transform and displaying a rotated photograph.
    internal static SKBitmap? Decode(byte[] input)
    {
        using var codec = SKCodec.Create(new MemoryStream(input));
        if (codec == null || codec.EncodedFormat != SKEncodedImageFormat.Jpeg ||
            codec.EncodedOrigin != SKEncodedOrigin.TopLeft || codec.Info.Width < 320 ||
            codec.Info.Height < 320 || (long)codec.Info.Width * codec.Info.Height > 24000000 ||
            codec.Info.Width > 3 * codec.Info.Height) return null;
        var bitmap = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success) return bitmap;
        bitmap.Dispose();
        return null;
    }

    internal static byte[] Encode(SKBitmap bitmap)
    {
        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        return data.ToArray();
    }

    internal static string[] Lines(GpsEvidence e)
    {
        var local = new DateTimeOffset(e.CapturedAt).ToOffset(TimeSpan.FromMinutes(e.OffsetMinutes));
        var place = string.Join(", ", new[] { e.Locality, e.District, e.State }.Where(x => !string.IsNullOrEmpty(x)));
        if (place.Length == 0) place = e.Address ?? "Address unavailable";
        return [
            "LANDZO    Property Location Evidence",
            place.Length > 58 ? place[..55] + "..." : place,
            FormattableString.Invariant($"Lat {e.Latitude:F6}   Lon {e.Longitude:F6}   ±{e.Accuracy:F1} m"),
            local.ToString("dd MMM yyyy   hh:mm tt 'UTC'zzz", System.Globalization.CultureInfo.InvariantCulture),
            $"Property ID  {e.ListingId}"
        ];
    }

    internal static byte[] Stamp(SKBitmap bitmap, string[] lines)
    {
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(36, 0, 70, 195), IsAntialias = true };
        using var face = SKTypeface.FromFamilyName("DejaVu Sans");
        using var font = new SKFont(face);
        float step = Math.Min(bitmap.Width / 24f, bitmap.Height / 17f);
        float top = bitmap.Height - step * 5.6f;
        canvas.DrawRect(0, top, bitmap.Width, bitmap.Height - top, paint);
        foreach (var line in lines)
        {
            paint.Color = line == lines[0] ? new SKColor(212,175,55) : SKColors.White;
            font.Size = step * .73f;
            font.Size *= Math.Min(1, bitmap.Width * .94f / font.MeasureText(line));
            canvas.DrawText(line, bitmap.Width * .03f, top += step, SKTextAlign.Left, font, paint);
        }
        canvas.Flush();
        return Encode(bitmap);
    }
}
