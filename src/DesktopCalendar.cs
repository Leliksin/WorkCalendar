using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class DesktopCalendar : ApplicationContext
{
    const int CtrlKey = 0x11;
    const int LeftButton = 0x01;
    const int RightButton = 0x02;
    const int SwapButtons = 23;
    readonly CalendarData data;
    readonly string path;
    readonly Timer refresh = new Timer { Interval = 2000 };
    readonly Timer pointer = new Timer { Interval = 20 };
    readonly NotifyIcon tray;
    readonly Icon appIcon;
    readonly ContextMenuStrip menu;
    DesktopSurface surface, gear;
    WidgetSettings popup;
    DateTime? selectedMonth;
    Rectangle widgetBounds;
    Size gearSize;
    Point dragOffset;
    DateTime renderedMinute;
    Rectangle renderedArea;
    bool dragging, acceptsDrag;

    public DesktopCalendar(CalendarData data, string path)
    {
        this.data = data;
        this.path = path;
        menu = new ContextMenuStrip();
        menu.Items.Add("Настройки календаря", null, Edit);
        menu.Items.Add("Выход", null, delegate { ExitThread(); });
        appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray = new NotifyIcon {
            Text = "Рабочий календарь", Icon = appIcon ?? SystemIcons.Application,
            ContextMenuStrip = menu, Visible = true
        };
        tray.DoubleClick += Edit;
        refresh.Tick += delegate { Refresh(false); };
        pointer.Tick += delegate { TrackPointer(); };
        Refresh(true);
        refresh.Start();
        pointer.Start();
    }

    void Edit(object sender, EventArgs args)
    {
        if (popup != null)
        {
            popup.Activate();
            return;
        }
        popup = new WidgetSettings(data, selectedMonth ?? DateTime.Today);
        popup.AppearanceChanged += delegate { Refresh(true); };
        popup.WorkChanged += delegate(DateTime date)
        {
            selectedMonth = date;
            Save();
            Refresh(true);
        };
        popup.MonthViewed += delegate(DateTime date) { selectedMonth = date; Refresh(true); };
        popup.FormClosed += delegate { popup = null; Save(); };
        popup.ShowNear(widgetBounds);
    }

    void Save()
    {
        try { data.Save(path); }
        catch (Exception ex)
        {
            if (!(ex is System.IO.IOException || ex is UnauthorizedAccessException)) throw;
            tray.ShowBalloonTip(3000, "Рабочий календарь", "Не удалось сохранить изменения.", ToolTipIcon.Warning);
        }
    }

    void BeginDrag()
    {
        if (!IsDown(CtrlKey)) return;
        var cursor = Cursor.Position;
        dragOffset = new Point(cursor.X - widgetBounds.Left, cursor.Y - widgetBounds.Top);
        dragging = true;
    }

    void TrackPointer()
    {
        if (surface == null) return;
        Point cursor = Cursor.Position;
        bool ctrl = IsDown(CtrlKey);
        if (dragging)
        {
            int primaryButton = GetSystemMetrics(SwapButtons) != 0 ? RightButton : LeftButton;
            if (!IsDown(primaryButton))
            {
                dragging = false;
                data.Look.Position = 0;
                data.X = widgetBounds.Left;
                data.Y = widgetBounds.Top;
                if (popup != null) popup.SetFreePosition();
                Save();
            }
            else
            {
                Rectangle area = Screen.FromPoint(cursor).WorkingArea;
                int x = Math.Max(area.Left, Math.Min(cursor.X - dragOffset.X, Math.Max(area.Left, area.Right - widgetBounds.Width)));
                int y = Math.Max(area.Top, Math.Min(cursor.Y - dragOffset.Y, Math.Max(area.Top, area.Bottom - widgetBounds.Height)));
                if (widgetBounds.Location != new Point(x, y)) Move(new Point(x, y));
            }
        }
        bool accept = dragging || (ctrl && widgetBounds.Contains(cursor));
        if (acceptsDrag == accept) return;
        acceptsDrag = accept;
        surface.SetInteractive(accept);
        gear.SetInteractive(!accept);
    }

    static bool IsDown(int key) { return GetAsyncKeyState(key) < 0; }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

    void Move(Point location)
    {
        widgetBounds.Location = location;
        var gearArea = DesktopSurface.ScaledGear(data.Look.Scale);
        surface.Move(location, widgetBounds.Size);
        gear.Move(new Point(location.X + gearArea.X, location.Y + gearArea.Y), gearSize);
    }

    void Refresh(bool force)
    {
        if (dragging) return;
        IntPtr host = DesktopSurface.FindDesktop();
        DateTime now = DateTime.Now;
        DateTime minute = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        Rectangle area = data.X.HasValue && data.Y.HasValue
            ? Screen.FromPoint(new Point(data.X.Value, data.Y.Value)).WorkingArea
            : Screen.PrimaryScreen.WorkingArea;
        if (!force && surface != null && gear != null && surface.AttachedTo(host) && gear.AttachedTo(host) && minute.Date == renderedMinute.Date && area == renderedArea)
        {
            if (minute != renderedMinute)
            {
                try
                {
                    using (Bitmap bitmap = DesktopSurface.DrawCalendar(data, now, selectedMonth))
                        surface.Display(bitmap, widgetBounds.Location, reposition: false);
                    renderedMinute = minute;
                }
                catch (Win32Exception)
                {
                    CloseSurface();
                    return;
                }
            }
            surface.KeepOnDesktop();
            gear.KeepOnDesktop();
            return;
        }
        CloseSurface();
        if (host == IntPtr.Zero) return;

        DesktopSurface pending = null, pendingGear = null;
        try
        {
            pending = new DesktopSurface(host);
            pending.PointerDown += BeginDrag;
            using (Bitmap bitmap = DesktopSurface.DrawCalendar(data, now, selectedMonth))
            {
                Point? custom = data.X.HasValue && data.Y.HasValue
                    ? (Point?)new Point(data.X.Value, data.Y.Value) : null;
                Point origin = data.Look.Locate(area, bitmap.Size, custom);
                pending.Display(bitmap, origin);
                widgetBounds = new Rectangle(origin, bitmap.Size);
                var button = DesktopSurface.ScaledGear(data.Look.Scale);
                gearSize = button.Size;
                using (var graphic = new Bitmap(button.Width, button.Height, PixelFormat.Format32bppPArgb))
                using (var draw = Graphics.FromImage(graphic))
                {
                    draw.SmoothingMode = SmoothingMode.AntiAlias;
                    DesktopSurface.DrawGear(draw, data.Look, new Rectangle(0, 0, button.Width, button.Height));
                    pendingGear = new DesktopSurface(host);
                    pendingGear.SetInteractive(true);
                    pendingGear.PointerDown += BeginDrag;
                    pendingGear.PointerUp += delegate { if (!dragging) Edit(this, EventArgs.Empty); };
                    pendingGear.Display(graphic, new Point(origin.X + button.X, origin.Y + button.Y));
                }
            }
            surface = pending;
            gear = pendingGear;
            acceptsDrag = false;
            renderedMinute = minute;
            renderedArea = area;
        }
        catch (Win32Exception)
        {
            if (pending != null) pending.Dispose();
            if (pendingGear != null) pendingGear.Dispose();
        }
    }

    void CloseSurface()
    {
        if (surface != null) surface.Dispose();
        if (gear != null) gear.Dispose();
        surface = null;
        gear = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refresh.Dispose();
            pointer.Dispose();
            if (popup != null) popup.Close();
            CloseSurface();
            tray.Dispose();
            if (appIcon != null) appIcon.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }
}

sealed class DesktopSurface : NativeWindow, IDisposable
{
    public static readonly Rectangle GearArea = new Rectangle(387, 34, 27, 27);
    const int Child = 0x40000000;
    const int Layered = 0x00080000;
    const int Transparent = 0x00000020;
    const int NoActivate = 0x08000000;
    const int Popup = unchecked((int)0x80000000);
    const uint NoMoveOrSize = 0x0003;
    const uint NoZOrder = 0x0004;
    const uint NoActivatePosition = 0x0010;
    const uint ShowWindow = 0x0040;
    const uint NoOwnerZOrder = 0x0200;
    readonly IntPtr host;
    readonly bool child;
    public event Action PointerDown, PointerUp;

    public DesktopSurface(IntPtr desktop)
    {
        host = desktop;
        CreateHandle(new CreateParams {
            Caption = "Рабочий календарь", Style = Popup,
            ExStyle = Layered | Transparent | NoActivate | 0x80, Width = 1, Height = 1
        });
        SetWindowLong(Handle, -16, Child);
        SetParent(Handle, desktop);
        child = GetParent(Handle) == desktop;
        if (!child) SetWindowLong(Handle, -16, Popup);
    }

    public bool AttachedTo(IntPtr desktop)
    {
        return Handle != IntPtr.Zero && host == desktop && (!child || GetParent(Handle) == desktop);
    }

    IntPtr DesktopOrder()
    {
        if (child) return IntPtr.Zero;
        IntPtr shell = GetAncestor(host, 2);
        IntPtr above = GetWindow(shell, 3);
        if (above == Handle) above = GetWindow(Handle, 3);
        if (above != IntPtr.Zero && (GetWindowLong(above, -20) & 0x00000008) != 0) return IntPtr.Zero;
        return above;
    }

    public void KeepOnDesktop()
    {
        if (!child && Handle != IntPtr.Zero)
            PlaceBehindApplications();
    }

    bool PlaceBehindApplications()
    {
        uint flags = NoMoveOrSize | NoActivatePosition | ShowWindow | NoOwnerZOrder;
        return SetWindowPos(Handle, DesktopOrder(), 0, 0, 0, 0, flags)
            || SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, flags);
    }

    public bool IsVisibleAndLocked()
    {
        int flags = GetWindowLong(Handle, -20);
        int required = Layered | Transparent | NoActivate;
        return IsWindowVisible(Handle) && (flags & required) == required;
    }

    public void SetInteractive(bool enabled)
    {
        if (Handle == IntPtr.Zero) return;
        int flags = GetWindowLong(Handle, -20);
        int updated = enabled ? flags & ~Transparent : flags | Transparent;
        if (updated != flags)
        {
            SetWindowLong(Handle, -20, updated);
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, NoMoveOrSize | NoZOrder | NoActivatePosition | 0x0020);
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21)
        {
            message.Result = new IntPtr(3);
            return;
        }
        if (message.Msg == 0x201 && PointerDown != null) PointerDown();
        if (message.Msg == 0x202 && PointerUp != null) PointerUp();
        base.WndProc(ref message);
    }
    public void Dispose() { if (Handle != IntPtr.Zero) DestroyHandle(); }

    public static IntPtr FindDesktop()
    {
        IntPtr result = IntPtr.Zero;
        EnumWindows(delegate (IntPtr window, IntPtr unused) {
            result = FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null);
            return result == IntPtr.Zero;
        }, IntPtr.Zero);
        return result;
    }

    public void Display(Bitmap bitmap, Point screenPosition, bool reposition = true)
    {
        IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
        if (dc == IntPtr.Zero) throw new Win32Exception();
        IntPtr pixels = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;
        try
        {
            pixels = bitmap.GetHbitmap(Color.FromArgb(0));
            previous = SelectObject(dc, pixels);
            if (previous == IntPtr.Zero || previous == new IntPtr(-1)) throw new Win32Exception();
            var size = new NativePoint { X = bitmap.Width, Y = bitmap.Height };
            var origin = new NativePoint();
            var blend = new Blend { ConstantAlpha = 255, Format = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref origin, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateLayeredWindow");
            if (reposition && !Move(screenPosition, bitmap.Size))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "SetWindowPos");
            if (reposition && !PlaceBehindApplications()) throw new Win32Exception(Marshal.GetLastWin32Error(), "Show desktop widget");
        }
        finally
        {
            if (previous != IntPtr.Zero && previous != new IntPtr(-1)) SelectObject(dc, previous);
            if (pixels != IntPtr.Zero) DeleteObject(pixels);
            DeleteDC(dc);
        }
    }

    public bool Move(Point screenPosition, Size size)
    {
        var position = new NativePoint { X = screenPosition.X, Y = screenPosition.Y };
        if (child) ScreenToClient(host, ref position);
        return SetWindowPos(Handle, IntPtr.Zero, position.X, position.Y, size.Width, size.Height,
            NoActivatePosition | NoZOrder);
    }

    const int ClockRowHeight = 38;

    public static Bitmap DrawCalendar(CalendarData data, DateTime now, DateTime? displayed = null)
    {
        DateTime today = now.Date;
        DateTime shown = displayed ?? today;
        DateTime first = new DateTime(shown.Year, shown.Month, 1);
        Month month = data.For(first);
        PayRules rules = data.Rules;
        var payouts = data.Payouts(first);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        int count = DateTime.DaysInMonth(first.Year, first.Month);
        int weeks = (offset + count + 6) / 7;
        int footer = 126 + ClockRowHeight + weeks * 37;
        CalendarLook look = data.Look;
        int extra = Math.Max(0, (look.FontScale - 100 + 4) / 5);
        int cardsTop = footer + 52 + extra * 2;
        int promoTop = cardsTop + 72 + extra * 2;
        int height = promoTop + 35 + extra;
        float zoom = look.Scale / 100f;
        var bitmap = new Bitmap((int)Math.Ceiling(432 * zoom), (int)Math.Ceiling(height * zoom), PixelFormat.Format32bppPArgb);
        using (Graphics canvas = Graphics.FromImage(bitmap))
        using (var background = new SolidBrush(Color.FromArgb((int)Math.Round(look.Opacity * 2.55), look.Paper)))
        using (var ink = new SolidBrush(look.Text))
        using (var peach = new SolidBrush(look.Mark))
        using (var pale = new SolidBrush(look.Wash))
        using (var outline = new Pen(Color.FromArgb(125, look.Secondary), 1))
        using (var border = new Pen(look.Text, 1.4f))
        using (Font title = look.Font(19, true))
        using (Font normal = look.Font(10, true))
        using (Font small = look.Font(8, true))
        using (Font amount = look.Font(12, true))
        {
            canvas.ScaleTransform(zoom, zoom);
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            canvas.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            canvas.CompositingMode = CompositingMode.SourceCopy;
            using (var body = look.Outline(new Rectangle(0, 0, 432, height)))
            {
                canvas.SetClip(body);
                canvas.FillPath(background, body);
            }
            canvas.CompositingMode = CompositingMode.SourceOver;
            bool cat = look.Preset == 0;
            if (cat)
            {
                using (var header = new GraphicsPath())
                {
                    header.AddLine(0, 0, 432, 0);
                    header.AddLine(432, 0, 432, 61);
                    header.AddBezier(432, 61, 404, 66, 385, 88, 352, 88);
                    header.AddBezier(352, 88, 321, 88, 313, 68, 282, 69);
                    header.AddBezier(282, 69, 261, 70, 258, 88, 237, 86);
                    header.AddBezier(237, 86, 219, 84, 224, 65, 198, 67);
                    header.AddBezier(198, 67, 117, 75, 58, 58, 0, 77);
                    header.CloseFigure();
                    canvas.FillPath(ink, header);
                }
                var previous = canvas.Save();
                canvas.TranslateTransform(-39, 2);
                DrawCat(canvas, ink, peach);
                canvas.Restore(previous);
            }
            else DrawOrnament(canvas, look, height - 134);
            string titleText = first.ToString("MMMM yyyy", Program.Russian);
            int titleY = look.Frame == 3 ? 44 : cat ? 31 : 36;
            WriteFit(canvas, char.ToUpper(titleText[0], Program.Russian) + titleText.Substring(1), title,
                cat ? CalendarLook.Contrast(look.Text) : look.Text, 21, titleY, 276);
            Write(canvas, "Рабочий календарь", small, cat ? look.Mark : look.Secondary, 23, titleY - 15);
            DrawGear(canvas, look, GearArea);
            CalendarClock.Draw(canvas, look, now);

            string[] week = { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ", "ВС" };
            for (int i = 0; i < week.Length; i++)
                Center(canvas, week[i], small, look.Secondary, new Rectangle(19 + i * 56, 95 + ClockRowHeight, 57, 17));
            for (int day = 1; day <= count; day++)
            {
                int slot = offset + day - 1;
                int x = 19 + slot % 7 * 56;
                int y = 116 + ClockRowHeight + slot / 7 * 37;
                DateTime date = first.AddDays(day - 1);
                bool included = month.Included(date);
                var circle = new Rectangle(x + 15, y, 26, 26);
                using (GraphicsPath dayShape = look.Day(circle))
                {
                    if (included) canvas.FillPath(peach, dayShape);
                    else if (look.DayShape != 3) canvas.DrawPath(outline, dayShape);
                    if (date == today.Date)
                    {
                        if (!included) canvas.FillPath(ink, dayShape);
                        canvas.DrawPath(border, dayShape);
                    }
                }
                Center(canvas, day.ToString(), normal,
                    included ? look.OnMark : date == today.Date ? CalendarLook.Contrast(look.Text) : look.Text, circle);
                if (included && month.Holiday(date))
                    WriteFit(canvas, "×2", small, look.Text, x + 40, y + 4, 17);
                List<string> labels;
                if (payouts.TryGetValue(date, out labels))
                    Center(canvas, labels.Count == 1 ? labels[0] : "Выплаты", small, look.Text,
                        new Rectangle(x, y + 26, 57, 12));
            }
            decimal[] sums = month.Totals(first, today);
            using (var total = Theme.Round(new Rectangle(14, footer, 404, 44 + extra * 2), 17)) canvas.FillPath(ink, total);
            WriteFit(canvas, "Заработано  " + Program.Money(rules.Net(sums[2]) + rules.Net(sums[3])),
                amount, CalendarLook.Contrast(look.Text), 25, footer + 4, rules.DeductTax ? 286 : 380);
            if (rules.DeductTax)
                WriteFit(canvas, "−" + rules.TaxPercent + "% учтено", small, CalendarLook.Contrast(look.Text), 312, footer + 9, 94);
            WriteFit(canvas, "План на месяц  " + Program.Money(rules.Net(sums[0]) + rules.Net(sums[1]) + rules.Net(month.BonusAmount)),
                small, CalendarLook.Contrast(look.Text), 27, footer + 27 + extra, 370);
            string[] names = { "Аванс", "Зарплата", "Премия" };
            string[] dates = { PayRules.DateLabel(rules.Advance(first, month)), PayRules.DateLabel(rules.Salary(first, month)),
                rules.BonusDates(first, month) };
            decimal[] totals = { sums[0], sums[1], month.BonusAmount };
            for (int i = 0; i < names.Length; i++)
            {
                int x = 14 + i * 137;
                using (var card = Theme.Round(new Rectangle(x, cardsTop, 130, 66 + extra * 2), 15)) canvas.FillPath(pale, card);
                x += 9;
                WriteFit(canvas, names[i] + " · " + dates[i], small, look.Secondary, x, cardsTop + 8, 118);
                WriteFit(canvas, Program.Money(rules.Net(totals[i])), amount, look.Text, x, cardsTop + 22 + extra, 117);
                if (i < 2) WriteFit(canvas, "Учтено " + Program.Money(rules.Net(sums[i + 2])),
                    small, look.Secondary, x, cardsTop + 46 + extra * 2, 118);
            }
            WriteFit(canvas, "Промокод · " + rules.PromoDates(first), small, look.Secondary, 23, promoTop + 3, 380);
        }
        return bitmap;
    }

    public static Rectangle ScaledGear(int scale)
    {
        float zoom = scale / 100f;
        return new Rectangle((int)(GearArea.X * zoom), (int)(GearArea.Y * zoom),
            (int)Math.Ceiling(GearArea.Width * zoom), (int)Math.Ceiling(GearArea.Height * zoom));
    }

    public static void DrawGear(Graphics canvas, CalendarLook look, Rectangle bounds)
    {
        using (var face = new SolidBrush(look.Mark))
        using (var pen = new Pen(look.OnMark, bounds.Width / 17f))
        {
            canvas.FillEllipse(face, bounds);
            float cx = bounds.Left + bounds.Width / 2f, cy = bounds.Top + bounds.Height / 2f;
            float r = bounds.Width * 0.235f;
            canvas.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
            canvas.DrawEllipse(pen, cx - r * 0.38f, cy - r * 0.38f, r * 0.76f, r * 0.76f);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                canvas.DrawLine(pen, cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a),
                    cx + r * 1.38f * (float)Math.Cos(a), cy + r * 1.38f * (float)Math.Sin(a));
            }
        }
    }

    static void DrawOrnament(Graphics canvas, CalendarLook look, int footer)
    {
        using (var pen = new Pen(look.Mark, 1.15f))
        using (var faint = new Pen(Color.FromArgb(140, look.Mark), 1))
        using (var fill = new SolidBrush(look.Mark))
        {
            if (look.Preset == 1 || look.Preset == 4) pen.DashStyle = DashStyle.Dot;
            canvas.DrawLine(pen, 22, 82, 410, 82);
            if (look.Preset == 1)
            {
                for (int i = 0; i < 18; i++)
                    canvas.FillRectangle(fill, 298 + i * 3, 26, i % 3 == 0 ? 2 : 1, 23);
            }
            else if (look.Preset == 3)
            {
                using (var display = Theme.Round(new Rectangle(301, 25, 70, 35), 9))
                    canvas.DrawPath(pen, display);
                for (int i = 0; i < 4; i++) canvas.DrawLine(pen, 311 + i * 14, 42, 320 + i * 14, 42);
            }
            else if (look.Preset == 4)
            {
                canvas.DrawPolygon(pen, new[] { new Point(307, 30), new Point(367, 24), new Point(329, 55), new Point(325, 39) });
                canvas.DrawLine(pen, 325, 39, 367, 24);
            }
            else if (look.Preset == 6)
            {
                canvas.DrawEllipse(pen, 323, 22, 43, 43);
                canvas.DrawEllipse(faint, 331, 30, 27, 27);
                canvas.DrawLine(pen, 305, 44, 377, 44);
                canvas.FillEllipse(fill, 349, 40, 8, 8);
            }
            else if (look.Preset == 7)
            {
                canvas.DrawRectangle(faint, 11, 12, 409, footer + 109);
                for (int i = 0; i < 11; i++)
                {
                    int height = 11 - Math.Abs(5 - i) * 2;
                    canvas.FillRectangle(fill, 319 + i * 4, 45 - height, 3, height * 2);
                }
            }
            else
            {
                if (look.Preset == 5) canvas.DrawRectangle(faint, 10, 11, 411, footer + 110);
                canvas.DrawBezier(pen, 299, 64, 328, 63, 337, 31, 372, 23);
                for (int i = 0; i < 5; i++)
                {
                    var state = canvas.Save();
                    canvas.TranslateTransform(346, 42);
                    canvas.RotateTransform(i * 72);
                    canvas.DrawEllipse(pen, -5, -17, 10, 17);
                    canvas.Restore(state);
                }
                canvas.FillEllipse(fill, 344, 40, 4, 4);
            }
        }
    }

    static void Write(Graphics canvas, string text, Font font, Color color, int x, int y)
    {
        using (var brush = new SolidBrush(color)) canvas.DrawString(text, font, brush, x, y);
    }

    static void WriteFit(Graphics canvas, string text, Font font, Color color, int x, int y, int width)
    {
        float actual = canvas.MeasureString(text, font).Width;
        if (actual <= width) { Write(canvas, text, font, color, x, y); return; }
        using (var smaller = new Font(font.FontFamily, Math.Max(5, font.Size * width / actual), font.Style))
            Write(canvas, text, smaller, color, x, y);
    }

    static void Center(Graphics canvas, string text, Font font, Color color, Rectangle bounds)
    {
        using (var brush = new SolidBrush(color))
        using (var alignment = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            canvas.DrawString(text, font, brush, bounds, alignment);
    }

    static void DrawCat(Graphics canvas, Brush ink, Brush peach)
    {
        canvas.FillEllipse(peach, 355, 14, 48, 48);
        using (var head = new GraphicsPath())
        using (var detail = new Pen(Theme.Bg, 1.2f))
        using (var white = new SolidBrush(Theme.Bg))
        {
            head.AddBezier(364, 37, 365, 32, 365, 26, 368, 23);
            head.AddBezier(368, 23, 371, 23, 374, 28, 375, 30);
            head.AddBezier(375, 30, 378, 29, 382, 29, 384, 30);
            head.AddBezier(384, 30, 388, 24, 391, 22, 392, 26);
            head.AddBezier(392, 26, 394, 31, 393, 33, 394, 37);
            head.AddBezier(394, 37, 400, 54, 382, 57, 371, 53);
            head.AddBezier(371, 53, 365, 52, 361, 46, 364, 37);
            head.CloseFigure();
            canvas.FillPath(ink, head);
            canvas.DrawEllipse(detail, 369, 36, 8, 8);
            canvas.DrawEllipse(detail, 382, 36, 8, 8);
            canvas.DrawLine(detail, 377, 40, 382, 40);
            canvas.FillEllipse(white, 378, 45, 3, 2);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Operation, Flags, ConstantAlpha, Format; }
    delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    static extern int SetWindowLong(IntPtr window, int index, int style);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window, ref NativePoint point);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dst, IntPtr point, ref NativePoint size, IntPtr src,
        ref NativePoint start, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("gdi32.dll", SetLastError = true)] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
}
