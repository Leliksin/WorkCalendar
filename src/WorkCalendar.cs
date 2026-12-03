using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Forms;

[DataContract]
sealed class Day
{
    [DataMember] public bool? Included;
    [DataMember] public decimal? Amount;
    [DataMember] public bool Holiday;
}

[DataContract]
sealed class Month
{
    [DataMember] public decimal Rate;
    [DataMember] public decimal Hours = 8;
    [DataMember] public bool Hourly;
    [DataMember] public int Schedule;
    [DataMember] public DateTime Anchor;
    [DataMember] public int Cutoff = 15;
    [DataMember] public DateTime? Advance, Salary, Bonus;
    [DataMember] public decimal BonusAmount;
    [DataMember] public Dictionary<int, Day> Days = new Dictionary<int, Day>();

    public bool Planned(DateTime date)
    {
        if (Schedule == 1) return date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday;
        if (Schedule == 2) return (((date.Date - Anchor.Date).Days % 4) + 4) % 4 < 2;
        return false;
    }

    public bool Included(DateTime date)
    {
        Day entry;
        return Days.TryGetValue(date.Day, out entry) && entry.Included.HasValue ? entry.Included.Value : Planned(date);
    }

    public decimal BaseAmount(DateTime date)
    {
        Day entry;
        return Days.TryGetValue(date.Day, out entry) && entry.Amount.HasValue
            ? entry.Amount.Value : StandardAmount;
    }

    public decimal StandardAmount { get { return decimal.Round(Rate * (Hourly ? Hours : 1), 2, MidpointRounding.AwayFromZero); } }

    public bool Holiday(DateTime date)
    {
        Day entry;
        return Days.TryGetValue(date.Day, out entry) && entry.Holiday;
    }

    public decimal Amount(DateTime date) { return BaseAmount(date) * (Holiday(date) ? 2 : 1); }

    public void Toggle(DateTime date)
    {
        bool include = !Included(date);
        Day entry;
        if (!Days.TryGetValue(date.Day, out entry)) Days[date.Day] = entry = new Day();
        entry.Included = include;
    }

    public decimal[] Totals(DateTime month, DateTime today)
    {
        var values = new decimal[5];
        for (int day = 1; day <= DateTime.DaysInMonth(month.Year, month.Month); day++)
        {
            DateTime date = month.AddDays(day - 1);
            if (!Included(date)) continue;
            int bucket = day <= Cutoff ? 0 : 1;
            decimal amount = Amount(date);
            values[bucket] += amount;
            if (date <= today.Date) values[2 + bucket] += amount;
            values[4]++;
        }
        return values;
    }
}

[DataContract]
sealed class CalendarData
{
    [DataMember] public Dictionary<string, Month> Months = new Dictionary<string, Month>();
    [DataMember] public int? X, Y;
    [DataMember] public CalendarLook Appearance;
    [DataMember] public PayRules Payments;

    public CalendarLook Look { get { return Appearance ?? (Appearance = new CalendarLook()); } }
    public PayRules Rules { get { return Payments ?? (Payments = new PayRules()); } }

    public static string Key(DateTime date) { return date.ToString("yyyy-MM", CultureInfo.InvariantCulture); }

    public Dictionary<DateTime, List<string>> Payouts(DateTime displayed)
    {
        var labels = new Dictionary<DateTime, List<string>>();
        var periods = new HashSet<DateTime>(Months.Keys.Select(key =>
            DateTime.ParseExact(key, "yyyy-MM", CultureInfo.InvariantCulture)));
        periods.Add(displayed);
        periods.Add(displayed.AddMonths(-1));
        foreach (DateTime period in periods)
        {
            Month month = For(period);
            AddPayout(labels, Rules.Advance(period, month), "Аванс");
            AddPayout(labels, Rules.Salary(period, month), "ЗП");
            AddPayout(labels, month.Bonus, "Премия");
        }
        return labels;
    }

    static void AddPayout(Dictionary<DateTime, List<string>> labels, DateTime? date, string name)
    {
        if (!date.HasValue) return;
        List<string> names;
        if (!labels.TryGetValue(date.Value, out names)) labels[date.Value] = names = new List<string>();
        if (!names.Contains(name)) names.Add(name);
    }

    public Month For(DateTime date)
    {
        string key = Key(date);
        Month month;
        if (Months.TryGetValue(key, out month)) return month;
        month = new Month { Anchor = date };
        var previous = Months.Where(item => string.CompareOrdinal(item.Key, key) < 0)
                             .OrderByDescending(item => item.Key, StringComparer.Ordinal).FirstOrDefault();
        if (previous.Value != null)
        {
            Month source = previous.Value;
            month.Rate = source.Rate;
            month.Hourly = source.Hourly;
            month.Hours = source.Hours;
            month.Schedule = source.Schedule;
            month.Anchor = source.Anchor;
            month.Cutoff = source.Cutoff;
        }
        return month;
    }

    public static CalendarData Load(string path)
    {
        if (!File.Exists(path)) return new CalendarData();
        using (var stream = File.OpenRead(path))
            return (CalendarData)new DataContractJsonSerializer(typeof(CalendarData)).ReadObject(stream);
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + ".tmp";
        try
        {
            using (var stream = File.Create(temp))
                new DataContractJsonSerializer(typeof(CalendarData)).WriteObject(stream, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

static class Theme
{
    public static readonly Color Bg = Color.FromArgb(255, 251, 246);
    public static readonly Color Panel = Color.FromArgb(255, 234, 209);
    public static readonly Color Work = Color.FromArgb(255, 180, 130);
    public static readonly Color Gold = Color.FromArgb(116, 55, 30);
    public static readonly Color Text = Color.FromArgb(26, 23, 43);
    public static readonly Color Muted = Color.FromArgb(101, 87, 100);
    public static readonly Color Line = Color.FromArgb(183, 162, 162);
    public static Font Font(float size, bool bold = false)
    {
        return new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    public static Label Label(string value, int x, int y, int width, int height, float size, Color color, bool bold = false)
    {
        return new Label { Text = value, Location = new Point(x, y), Size = new Size(width, height),
            Font = Font(size, bold), ForeColor = color, TextAlign = ContentAlignment.MiddleLeft };
    }

    public static Button Button(string value, int x, int y, int width, int height, EventHandler click)
    {
        var button = new RoundedButton { Text = value, Location = new Point(x, y), Size = new Size(width, height),
            Font = Font(9), ForeColor = Text, BackColor = Panel, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        button.FlatAppearance.BorderColor = Panel;
        if (click != null) button.Click += click;
        return button;
    }

    public static GraphicsPath Round(Rectangle bounds, int radius)
    {
        int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    sealed class RoundedButton : Button
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? Bg : Parent.BackColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            OnPaintBackground(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
            using (var shape = Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
            using (var fill = new SolidBrush(hover ? ControlPaint.Light(BackColor, 0.18f) : BackColor))
            using (var outline = new Pen(Focused ? Theme.Text : FlatAppearance.BorderColor, Focused ? 1.5f : 1))
            {
                e.Graphics.FillPath(fill, shape);
                e.Graphics.DrawPath(outline, shape);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}

sealed class Settings : Form
{
    readonly NumericUpDown rate, hours, cutoff, bonusAmount;
    readonly ComboBox schedule, payMode;
    readonly DateTimePicker anchor, advance, salary, bonus;

    public Settings(DateTime date, Month month)
    {
        Text = "Настройки месяца";
        ClientSize = new Size(452, 524);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Controls.Add(Theme.Label(date.ToString("MMMM yyyy", Program.Russian), 20, 12, 405, 34, 20, Theme.Text, true));

        schedule = Choice("График", 63, new[] { "Отмечаю вручную", "5/2 · Пн–Пт", "2/2 · две смены, два выходных" }, month.Schedule);
        anchor = DateField("Первая смена цикла 2/2", 104, month.Anchor, date, false);
        anchor.Enabled = month.Schedule == 2;
        schedule.SelectedIndexChanged += delegate { anchor.Enabled = schedule.SelectedIndex == 2; };
        payMode = Choice("Оплата", 145, new[] { "За смену", "За час" }, month.Hourly ? 1 : 0);
        rate = Number("Ставка, ₽", 186, month.Rate, 0, 10000000, 2);
        hours = Number("Часов в смене", 227, month.Hours, 0.01m, 24, 2);
        hours.Enabled = month.Hourly;
        payMode.SelectedIndexChanged += delegate { hours.Enabled = payMode.SelectedIndex == 1; };
        cutoff = Number("Дни аванса · с 1-го по", 268, month.Cutoff, 1, 31, 0);
        advance = DateField("Своя дата аванса", 313, month.Advance, date, true);
        salary = DateField("Своя дата зарплаты", 350, month.Salary, date.AddMonths(1), true);
        bonus = DateField("Точная дата премии", 387, month.Bonus, date, true);
        bonusAmount = Number("Премия и доплаты, ₽", 424, month.BonusAmount, 0, 10000000, 2);
        var save = Theme.Button("Сохранить", 206, 475, 105, 32, null);
        var cancel = Theme.Button("Отмена", 321, 475, 102, 32, null);
        save.DialogResult = DialogResult.OK;
        cancel.DialogResult = DialogResult.Cancel;
        Controls.AddRange(new Control[] { save, cancel });
        AcceptButton = save;
        CancelButton = cancel;
    }

    void Caption(string label, int y)
    {
        Controls.Add(Theme.Label(label, 20, y, 184, 28, 9.5f, Theme.Muted));
    }

    ComboBox Choice(string label, int y, string[] options, int index)
    {
        Caption(label, y);
        var input = new ComboBox { Location = new Point(206, y), Width = 217, DropDownStyle = ComboBoxStyle.DropDownList };
        input.Items.AddRange(options);
        input.SelectedIndex = index;
        Controls.Add(input);
        return input;
    }

    NumericUpDown Number(string label, int y, decimal value, decimal min, decimal max, int decimals)
    {
        Caption(label, y);
        var input = new NumericUpDown { Location = new Point(206, y), Width = 217, DecimalPlaces = decimals,
            Minimum = min, Maximum = max, Value = value, ThousandsSeparator = true };
        Controls.Add(input);
        return input;
    }

    DateTimePicker DateField(string label, int y, DateTime? value, DateTime fallback, bool optional)
    {
        Caption(label, y);
        var input = new DateTimePicker { Location = new Point(206, y), Width = 217, ShowCheckBox = optional,
            Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = value ?? fallback };
        input.Checked = value.HasValue || !optional;
        Controls.Add(input);
        return input;
    }

    public void Apply(Month month)
    {
        month.Rate = rate.Value;
        month.Hours = hours.Value;
        month.Hourly = payMode.SelectedIndex == 1;
        month.Schedule = schedule.SelectedIndex;
        month.Anchor = anchor.Value.Date;
        month.Cutoff = (int)cutoff.Value;
        month.Advance = advance.Checked ? (DateTime?)advance.Value.Date : null;
        month.Salary = salary.Checked ? (DateTime?)salary.Value.Date : null;
        month.Bonus = bonus.Checked ? (DateTime?)bonus.Value.Date : null;
        month.BonusAmount = bonusAmount.Value;
    }
}

static class Program
{
    public static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static string Money(decimal amount) { return amount.ToString("#,0.##", Russian) + " ₽"; }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        CultureInfo.CurrentCulture = Russian;
        CultureInfo.CurrentUICulture = Russian;
        if (args.Length == 2 && args[0] == "--self-test")
        {
            try { Verify(args[1]); return 0; }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(args[1], "error.txt"), ex.ToString());
                return 1;
            }
        }

        using (var mutex = new System.Threading.Mutex(false, "Local\\WorkCalendarCommunity"))
        {
            bool owned;
            try { owned = mutex.WaitOne(0); }
            catch (System.Threading.AbandonedMutexException) { owned = true; }
            if (!owned)
            {
                MessageBox.Show("Календарь уже открыт.", "Рабочий календарь");
                return 0;
            }
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WorkCalendarCommunity", "calendar.json");
                CalendarData data;
                try { data = CalendarData.Load(path); }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is SerializationException || ex is UnauthorizedAccessException)) throw;
                    MessageBox.Show("Не удалось прочитать сохранённый календарь.", "Рабочий календарь",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                using (var desktop = new DesktopCalendar(data, path))
                    Application.Run(desktop);
                return 0;
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    static void Verify(string testDirectory)
    {
        var today = DateTime.Today;
        var first = new DateTime(today.Year, today.Month, 1);
        var calendar = new CalendarData();
        var month = calendar.For(first);
        var rules = calendar.Rules;
        if (month.Included(first) || month.Rate != 0 || rules.Advance(first, month).HasValue ||
            rules.Salary(first, month).HasValue || rules.DeductTax || rules.TaxPercent != 0)
            throw new Exception("A fresh calendar should start with blank payment settings.");
        rules.DeductTax = true;
        rules.TaxPercent = 100;
        if (rules.Net(1) != 0) throw new Exception("Configurable deduction.");
        rules.DeductTax = false;
        rules.TaxPercent = 0;
        month.Schedule = 2;
        calendar.Months[CalendarData.Key(first)] = month;
        using (var picture = DesktopSurface.DrawCalendar(calendar, today))
        {
            IntPtr host = DesktopSurface.FindDesktop();
            if (host == IntPtr.Zero) throw new Exception("Desktop host not found.");
            using (var desktop = new DesktopSurface(host))
            {
                desktop.Display(picture, new Point(50, 50));
                Application.DoEvents();
                if (!desktop.IsVisibleAndLocked()) throw new Exception("Desktop widget did not appear.");
            }
        }
        using (var preview = new Bitmap(880, 456))
        using (Graphics canvas = Graphics.FromImage(preview))
        {
            canvas.Clear(Color.FromArgb(78, 71, 82));
            for (int i = 0; i < CalendarLook.Presets.Length; i++)
            {
                calendar.Look.UsePreset(i);
                using (Bitmap sample = DesktopSurface.DrawCalendar(calendar, today))
                    canvas.DrawImage(sample, 5 + i % 4 * 219, 4 + i / 4 * 226, 216, 223);
            }
            preview.Save(Path.Combine(testDirectory, "themes.png"));
        }
        using (var popup = new WidgetSettings(calendar, today))
        {
            popup.ShowNear(new Rectangle(200, 80, 432, 445));
            Application.DoEvents();
            if (!popup.Visible || popup.ShowInTaskbar) throw new Exception("Settings popup did not appear.");
        }
        File.WriteAllText(Path.Combine(testDirectory, "passed.txt"), "OK");
    }
}
