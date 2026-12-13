using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;

static class CalendarClock
{
    const int TileSize = 96;
    const int IconSize = 28;
    // Rows of the atlas are the original duet, cats, LCD, and copper.
    static readonly int[] RowsByPreset = { 1, 0, 0, 2, 0, 3, 0, 3 };
    static readonly Lazy<Bitmap> Icons = new Lazy<Bitmap>(LoadIcons);

    public static void Draw(Graphics canvas, CalendarLook look, DateTime now)
    {
        string time = now.ToString("h:mm", CultureInfo.InvariantCulture);
        string period = now.Hour < 12 ? "AM" : "PM";
        using (Font digits = look.Font(16, true))
        using (Font letters = look.Font(9, true))
        using (var ink = new SolidBrush(look.Text))
        using (var align = new StringFormat(StringFormat.GenericTypographic) {
            LineAlignment = StringAlignment.Center
        })
        {
            float timeWidth = canvas.MeasureString(time, digits, PointF.Empty, align).Width;
            float periodWidth = look.ShowClockLetters
                ? canvas.MeasureString(period, letters, PointF.Empty, align).Width : IconSize;
            const int gap = 7;
            float left = (432 - timeWidth - gap - periodWidth) / 2;
            canvas.DrawString(time, digits, ink, new RectangleF(left, 89, timeWidth + 2, 36), align);
            float periodX = left + timeWidth + gap;
            if (look.ShowClockLetters)
            {
                canvas.DrawString(period, letters, ink, new RectangleF(periodX, 89, periodWidth + 2, 36), align);
                return;
            }

            var source = new Rectangle(now.Hour < 12 ? 0 : TileSize,
                RowsByPreset[look.Preset] * TileSize, TileSize, TileSize);
            InterpolationMode original = canvas.InterpolationMode;
            canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
            canvas.DrawImage(Icons.Value, new RectangleF(periodX, 93, IconSize, IconSize), source, GraphicsUnit.Pixel);
            canvas.InterpolationMode = original;
        }
    }

    static Bitmap LoadIcons()
    {
        using (Stream stream = typeof(CalendarClock).Assembly.GetManifestResourceStream("ClockPeriods"))
        using (var resource = new Bitmap(stream))
            return new Bitmap(resource);
    }
}
