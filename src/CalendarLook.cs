using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.Serialization;

[DataContract]
sealed class CalendarLook
{
    [DataMember] public int Preset, Frame, DayShape, Position;
    [DataMember] public int Opacity = 86, Scale = 100;
    [DataMember] public int? TextScale;
    [DataMember] public bool ShowClockLetters;
    public int FontScale { get { return TextScale ?? 100; } }
    [DataMember] public string Family = "Segoe UI";
    [DataMember] public int? Background, Accent, Ink;

    public static readonly string[] Presets = {
        "Персиковый кот", "Кинобилет", "Золотые лилии", "Монохромный дисплей",
        "Тушь и бумага", "Медная готика", "Орбиты", "Тёмное фэнтези"
    };
    public static readonly string[] Frames = { "Скруглённая", "Прямоугольная", "Билет", "Арка", "Скошенные углы" };
    public static readonly string[] Days = { "Круги", "Скруглённые квадраты", "Ромбы", "Без рамок", "Розетки" };
    public static readonly string[] Positions = { "Свободное", "Слева сверху", "Справа сверху", "Слева снизу", "Справа снизу", "По центру" };

    public void UsePreset(int index)
    {
        Preset = index;
        Frame = new[] { 0, 2, 3, 0, 0, 4, 3, 4 }[index];
        DayShape = new[] { 0, 1, 4, 1, 3, 2, 0, 1 }[index];
        Family = new[] { "Segoe UI", "Courier New", "Georgia", "Consolas", "Georgia", "Georgia", "Segoe UI", "Palatino Linotype" }[index];
        Background = Accent = Ink = null;
    }

    public Color Paper { get { return Read(Background, 0xFFFBF6, 0xF5F2E8, 0x232423, 0xE2E5E3, 0xD6CEB6, 0x17151B, 0x161624, 0x211C19); } }
    public Color Mark { get { return Read(Accent, 0xFFB482, 0x272321, 0xCEBA8A, 0x29403E, 0xA9A882, 0xEEA365, 0xE8D0A7, 0xCB9C71); } }
    public Color Text { get { return Read(Ink, 0x1A172B, 0x171416, 0xF3E7CC, 0x172924, 0x262621, 0xF3EBE2, 0xF2EEFC, 0xEEE0CB); } }
    public Color Secondary { get { return Mix(Paper, Text, 0.79); } }
    public Color Wash { get { return Mix(Paper, Mark, Paper.GetBrightness() < 0.5f ? 0.15 : 0.23); } }
    public Color OnMark { get { return Contrast(Mark); } }
    public static Color Contrast(Color color) { return color.GetBrightness() < 0.52f ? Color.FromArgb(255, 249, 239) : Color.FromArgb(25, 22, 32); }
    static Color Mix(Color a, Color b, double weight)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * weight),
            (int)(a.G + (b.G - a.G) * weight), (int)(a.B + (b.B - a.B) * weight));
    }
    Color Read(int? custom, params int[] palette) { return Color.FromArgb(unchecked((int)0xFF000000) | (custom ?? palette[Preset])); }

    public Font Font(float size, bool bold = false)
    {
        return new Font(Family ?? "Segoe UI", size * FontScale / 100f, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    public Point Locate(Rectangle area, Size size, Point? custom)
    {
        int left = area.Left + 18, top = area.Top + 18;
        int right = Math.Max(left, area.Right - size.Width - 18);
        int bottom = Math.Max(top, area.Bottom - size.Height - 18);
        switch (Position)
        {
            case 1: return new Point(left, top);
            case 2: return new Point(right, top);
            case 3: return new Point(left, bottom);
            case 4: return new Point(right, bottom);
            case 5: return new Point(area.Left + Math.Max(0, (area.Width - size.Width) / 2),
                                     area.Top + Math.Max(0, (area.Height - size.Height) / 2));
            default:
                Point point = custom ?? new Point(right, bottom);
                return new Point(Math.Max(area.Left, Math.Min(point.X, Math.Max(area.Left, area.Right - size.Width))),
                                 Math.Max(area.Top, Math.Min(point.Y, Math.Max(area.Top, area.Bottom - size.Height))));
        }
    }

    public GraphicsPath Outline(Rectangle bounds)
    {
        if (Frame == 0) return Theme.Round(bounds, 28);
        if (Frame == 2)
        {
            var ticket = new GraphicsPath(FillMode.Alternate);
            ticket.AddRectangle(bounds);
            for (int x = bounds.Left + 22; x < bounds.Right - 10; x += 32)
            {
                ticket.AddEllipse(x - 7, bounds.Top - 7, 14, 14);
                ticket.AddEllipse(x - 7, bounds.Bottom - 7, 14, 14);
            }
            return ticket;
        }
        var path = new GraphicsPath();
        if (Frame == 3)
        {
            path.AddBezier(bounds.Left, 45, bounds.Left, -15, bounds.Right, -15, bounds.Right, 45);
            path.AddLine(bounds.Right, 45, bounds.Right, bounds.Bottom - 42);
            path.AddBezier(bounds.Right, bounds.Bottom - 42, bounds.Right, bounds.Bottom + 9,
                bounds.Left, bounds.Bottom + 9, bounds.Left, bounds.Bottom - 42);
            path.CloseFigure();
        }
        else if (Frame == 4)
        {
            int r = 18;
            path.AddPolygon(new[] { new Point(r, 0), new Point(bounds.Right - r, 0), new Point(bounds.Right, r),
                new Point(bounds.Right, bounds.Bottom - r), new Point(bounds.Right - r, bounds.Bottom),
                new Point(r, bounds.Bottom), new Point(0, bounds.Bottom - r), new Point(0, r) });
        }
        else path.AddRectangle(bounds);
        return path;
    }

    public GraphicsPath Day(Rectangle bounds)
    {
        if (DayShape == 1) return Theme.Round(bounds, 6);
        var p = new GraphicsPath();
        if (DayShape == 2 || DayShape == 4)
        {
            int cx = bounds.Left + bounds.Width / 2, cy = bounds.Top + bounds.Height / 2;
            int vertices = DayShape == 2 ? 4 : 16;
            var points = new PointF[vertices];
            for (int i = 0; i < vertices; i++)
            {
                double angle = Math.PI * 2 * i / vertices - Math.PI / 2;
                float radius = DayShape == 2 || i % 2 == 0 ? 14 : 11.5f;
                points[i] = new PointF(cx + (float)Math.Cos(angle) * radius, cy + (float)Math.Sin(angle) * radius);
            }
            p.AddPolygon(points);
        }
        else p.AddEllipse(bounds);
        return p;
    }
}
