using System;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

sealed class WidgetSettings : Form
{
    readonly CalendarData data;
    readonly ComboBox presets, frames, shapes, fonts, positions;
    readonly TrackBar opacity, zoom, textZoom;
    readonly Label opacityValue, zoomValue, textZoomValue, dayPreview;
    readonly Button paper, accent, ink;
    readonly DateTimePicker date;
    readonly CheckBox included, custom, holiday, clockLetters;
    readonly NumericUpDown amount;
    bool updating;

    public event Action AppearanceChanged;
    public event Action<DateTime> WorkChanged, MonthViewed;

    public WidgetSettings(CalendarData data, DateTime selected)
    {
        this.data = data;
        Text = "Настройки календаря";
        ClientSize = new Size(380, 462);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Font(9);
        KeyPreview = true;
        KeyDown += delegate(object sender, KeyEventArgs key) { if (key.KeyCode == Keys.Escape) Close(); };

        Controls.Add(Theme.Label("Настройки календаря", 15, 8, 320, 32, 13, Theme.Text, true));
        var close = Theme.Button("×", 338, 8, 28, 27, delegate { Close(); });
        close.AccessibleName = "Закрыть настройки";
        Controls.Add(close);
        var tabs = new TabControl { Location = new Point(12, 45), Size = new Size(356, 405) };
        var appearance = new TabPage("Внешний вид") { BackColor = Theme.Bg };
        var work = new TabPage("Смены и выплаты") { BackColor = Theme.Bg };
        var rules = new TabPage("Правила выплат") { BackColor = Theme.Bg };
        tabs.TabPages.AddRange(new[] { appearance, work, rules });
        Controls.Add(tabs);

        presets = Pick(appearance, "Стиль", 9, CalendarLook.Presets);
        frames = Pick(appearance, "Форма виджета", 44, CalendarLook.Frames);
        shapes = Pick(appearance, "Форма дней", 79, CalendarLook.Days);
        using (var installed = new InstalledFontCollection())
            fonts = Pick(appearance, "Шрифт", 114, installed.Families.Select(f => f.Name).OrderBy(n => n).ToArray());
        positions = Pick(appearance, "Положение", 149, CalendarLook.Positions);
        opacity = Slider(appearance, "Плотность фона", 183, 15, 100, out opacityValue);
        zoom = Slider(appearance, "Масштаб", 223, 60, 150, out zoomValue);
        textZoom = Slider(appearance, "Масштаб текста", 263, 80, 140, out textZoomValue);
        paper = ColorButton(appearance, "Фон", 12, delegate { return data.Look.Paper; }, color => data.Look.Background = color.ToArgb());
        accent = ColorButton(appearance, "Акцент", 119, delegate { return data.Look.Mark; }, color => data.Look.Accent = color.ToArgb());
        ink = ColorButton(appearance, "Текст", 226, delegate { return data.Look.Text; }, color => data.Look.Ink = color.ToArgb());

        clockLetters = new CheckBox {
            Text = "Включить буквы", Location = new Point(12, 348), AutoSize = true
        };
        appearance.Controls.Add(clockLetters);
        clockLetters.CheckedChanged += delegate {
            if (updating) return;
            data.Look.ShowClockLetters = clockLetters.Checked;
            Changed();
        };

        presets.SelectedIndexChanged += delegate {
            if (updating || presets.SelectedIndex < 0) return;
            data.Look.UsePreset(presets.SelectedIndex);
            ShowLook();
            Changed();
        };
        frames.SelectedIndexChanged += delegate { if (!updating) { data.Look.Frame = frames.SelectedIndex; Changed(); } };
        shapes.SelectedIndexChanged += delegate { if (!updating) { data.Look.DayShape = shapes.SelectedIndex; Changed(); } };
        fonts.SelectedIndexChanged += delegate { if (!updating && fonts.SelectedIndex >= 0) { data.Look.Family = (string)fonts.SelectedItem; Changed(); } };
        positions.SelectedIndexChanged += delegate { if (!updating) { data.Look.Position = positions.SelectedIndex; Changed(); } };
        opacity.ValueChanged += delegate { if (!updating) { data.Look.Opacity = opacity.Value; Changed(); } };
        zoom.ValueChanged += delegate { if (!updating) { data.Look.Scale = zoom.Value; Changed(); } };
        textZoom.ValueChanged += delegate { if (!updating) { data.Look.TextScale = textZoom.Value; Changed(); } };

        work.Controls.Add(Theme.Label("Дата", 13, 17, 100, 25, 9.5f, Theme.Text));
        date = new DateTimePicker { Location = new Point(114, 18), Width = 218, Format = DateTimePickerFormat.Custom,
            CustomFormat = "dd MMMM yyyy", MinDate = new DateTime(1900, 1, 1), MaxDate = new DateTime(2099, 12, 31),
            Value = selected.Date };
        included = new CheckBox { Text = "Учитывать этот день", Location = new Point(13, 60), Width = 310 };
        holiday = new CheckBox { Text = "Праздничная смена · оплата ×2", Location = new Point(13, 92), Width = 320 };
        custom = new CheckBox { Text = "Своя базовая сумма, ₽", Location = new Point(13, 125), Width = 191 };
        amount = new NumericUpDown { Location = new Point(207, 124), Width = 125, Maximum = 240000000,
            DecimalPlaces = 2, ThousandsSeparator = true };
        dayPreview = Theme.Label("", 13, 157, 319, 28, 9.5f, Theme.Muted);
        var save = Theme.Button("Сохранить день", 13, 193, 319, 34, SaveDay);
        var month = Theme.Button("График, ставка и даты выплат", 13, 243, 319, 36, EditMonth);
        work.Controls.AddRange(new Control[] { date, included, holiday, custom, amount, dayPreview, save, month });
        date.ValueChanged += delegate {
            ShowDay();
            if (MonthViewed != null) MonthViewed(date.Value.Date);
        };
        custom.CheckedChanged += delegate { amount.Enabled = custom.Checked; UpdateDayPreview(); };
        included.CheckedChanged += delegate { UpdateDayPreview(); };
        holiday.CheckedChanged += delegate { UpdateDayPreview(); };
        amount.ValueChanged += delegate { UpdateDayPreview(); };
        BuildRules(rules);
        ShowLook();
        ShowDay();
    }

    static ComboBox Pick(Control page, string caption, int y, string[] items)
    {
        page.Controls.Add(Theme.Label(caption, 12, y, 128, 27, 9, Theme.Text));
        var control = new ComboBox { Location = new Point(145, y + 3), Width = 188, DropDownStyle = ComboBoxStyle.DropDownList };
        control.Items.AddRange(items);
        page.Controls.Add(control);
        return control;
    }

    static TrackBar Slider(Control page, string caption, int y, int min, int max, out Label value)
    {
        page.Controls.Add(Theme.Label(caption, 12, y + 4, 125, 22, 9, Theme.Text));
        var track = new TrackBar { Location = new Point(137, y), Size = new Size(146, 32), Minimum = min,
            Maximum = max, TickStyle = TickStyle.None, AutoSize = false, AccessibleName = caption,
            SmallChange = 1, LargeChange = 5 };
        value = Theme.Label("", 288, y + 4, 44, 22, 9, Theme.Text);
        page.Controls.AddRange(new Control[] { track, value });
        return track;
    }

    Button ColorButton(Control page, string caption, int x, Func<Color> current, Action<Color> set)
    {
        var button = Theme.Button(caption, x, 310, 101, 28, null);
        button.Click += delegate {
            using (var chooser = new ColorDialog { Color = current(), FullOpen = true })
            {
                if (chooser.ShowDialog(this) != DialogResult.OK) return;
                set(chooser.Color);
                Changed();
            }
        };
        page.Controls.Add(button);
        return button;
    }

    void ShowLook()
    {
        updating = true;
        CalendarLook look = data.Look;
        presets.SelectedIndex = look.Preset;
        frames.SelectedIndex = look.Frame;
        shapes.SelectedIndex = look.DayShape;
        fonts.SelectedItem = look.Family;
        positions.SelectedIndex = look.Position;
        opacity.Value = look.Opacity;
        zoom.Value = look.Scale;
        textZoom.Value = look.FontScale;
        clockLetters.Checked = look.ShowClockLetters;
        updating = false;
        UpdateLookLabels();
    }

    public void SetFreePosition()
    {
        updating = true;
        positions.SelectedIndex = 0;
        updating = false;
    }

    void Changed()
    {
        UpdateLookLabels();
        if (AppearanceChanged != null) AppearanceChanged();
    }

    void UpdateLookLabels()
    {
        opacityValue.Text = opacity.Value + "%";
        zoomValue.Text = zoom.Value + "%";
        textZoomValue.Text = textZoom.Value + "%";
        ColorSwatch(paper, data.Look.Paper);
        ColorSwatch(accent, data.Look.Mark);
        ColorSwatch(ink, data.Look.Text);
    }

    static void ColorSwatch(Button button, Color color)
    {
        button.BackColor = color;
        button.ForeColor = CalendarLook.Contrast(color);
        button.FlatAppearance.BorderColor = Theme.Line;
        button.Invalidate();
    }

    static DateTime First(DateTime value) { return new DateTime(value.Year, value.Month, 1); }

    void ShowDay()
    {
        DateTime day = date.Value.Date;
        Month month = data.For(First(day));
        Day entry;
        month.Days.TryGetValue(day.Day, out entry);
        included.Checked = month.Included(day);
        holiday.Checked = month.Holiday(day);
        custom.Checked = entry != null && entry.Amount.HasValue;
        amount.Enabled = custom.Checked;
        amount.Value = month.BaseAmount(day);
        UpdateDayPreview();
    }

    void UpdateDayPreview()
    {
        decimal basis = custom.Checked ? amount.Value : data.For(First(date.Value)).StandardAmount;
        decimal gross = included.Checked ? basis * (holiday.Checked ? 2 : 1) : 0m;
        dayPreview.Text = !included.Checked ? "День исключён из расчёта"
            : "За смену до вычета  " + Program.Money(gross);
    }

    void SaveDay(object sender, EventArgs args)
    {
        DateTime day = date.Value.Date;
        Month month = data.For(First(day));
        month.Days[day.Day] = new Day { Included = included.Checked, Holiday = holiday.Checked,
            Amount = custom.Checked ? (decimal?)amount.Value : null };
        Store(day, month);
    }

    void EditMonth(object sender, EventArgs args)
    {
        DateTime day = date.Value.Date;
        Month month = data.For(First(day));
        using (var settings = new Settings(First(day), month))
        {
            settings.FormBorderStyle = FormBorderStyle.None;
            settings.StartPosition = FormStartPosition.Manual;
            PositionNear(settings, Bounds);
            if (settings.ShowDialog(this) != DialogResult.OK) return;
            settings.Apply(month);
            Store(day, month);
            ShowDay();
        }
    }

    void Store(DateTime day, Month month)
    {
        data.Months[CalendarData.Key(day)] = month;
        if (WorkChanged != null) WorkChanged(day);
    }

    void BuildRules(Control page)
    {
        PayRules rules = data.Rules;
        page.Controls.Add(Theme.Label("Выплата", 12, 6, 135, 23, 9, Theme.Muted, true));
        page.Controls.Add(Theme.Label("День / с", 169, 6, 74, 23, 9, Theme.Muted, true));
        page.Controls.Add(Theme.Label("По", 258, 6, 55, 23, 9, Theme.Muted, true));
        page.Controls.Add(Theme.Label("Зарплата", 12, 32, 145, 24, 9.5f, Theme.Text));
        page.Controls.Add(Theme.Label("Аванс", 12, 62, 145, 24, 9.5f, Theme.Text));
        page.Controls.Add(Theme.Label("Премия и доплаты", 12, 92, 153, 24, 9.5f, Theme.Text));
        page.Controls.Add(Theme.Label("Промокод", 12, 122, 145, 24, 9.5f, Theme.Text));
        var salary = RuleDay(page, 169, 34, rules.SalaryDay, "День зарплаты");
        var advance = RuleDay(page, 169, 64, rules.AdvanceDay, "День аванса");
        var bonusStart = RuleDay(page, 169, 94, rules.BonusStart, "Премия с");
        var bonusEnd = RuleDay(page, 258, 94, rules.BonusEnd, "Премия по");
        var promoStart = RuleDay(page, 169, 124, rules.PromoStart, "Промокод с");
        var promoEnd = RuleDay(page, 258, 124, rules.PromoEnd, "Промокод по");
        var next = new CheckBox { Location = new Point(12, 151), Width = 320, Text = "Зарплата за месяц приходит в следующем", Checked = rules.SalaryNextMonth };
        var tax = new CheckBox { Location = new Point(12, 180), Width = 190, Text = "Вычитать налог, %", Checked = rules.DeductTax };
        var taxRate = new NumericUpDown { Location = new Point(258, 180), Width = 71, Maximum = 100, DecimalPlaces = 2,
            Value = rules.TaxPercent, Enabled = rules.DeductTax, AccessibleName = "Ставка налога" };
        tax.CheckedChanged += delegate { taxRate.Enabled = tax.Checked; };
        var note = new TextBox { Location = new Point(12, 231), Width = 320, Height = 44, Multiline = true,
            MaxLength = 180, Text = rules.BonusNote, AccessibleName = "Примечание к премии" };
        var feedback = Theme.Label("0 в поле даты означает, что день не задан.", 12, 280, 320, 21, 8.5f, Theme.Muted);
        var save = Theme.Button("Сохранить правила", 12, 307, 151, 31, delegate {
            if ((bonusEnd.Value != 0 && bonusStart.Value > bonusEnd.Value) ||
                (promoEnd.Value != 0 && promoStart.Value > promoEnd.Value))
            {
                feedback.Text = "Начало периода должно быть раньше конца или совпадать.";
                return;
            }
            rules.AdvanceDay = (int)advance.Value;
            rules.SalaryDay = (int)salary.Value;
            rules.BonusStart = (int)bonusStart.Value;
            rules.BonusEnd = (int)bonusEnd.Value;
            rules.PromoStart = (int)promoStart.Value;
            rules.PromoEnd = (int)promoEnd.Value;
            rules.SalaryNextMonth = next.Checked;
            rules.DeductTax = tax.Checked;
            rules.TaxPercent = taxRate.Value;
            rules.BonusNote = note.Text.Trim();
            feedback.Text = "Правила сохранены.";
            UpdateDayPreview();
            if (WorkChanged != null) WorkChanged(date.Value.Date);
        });
        var details = Theme.Button("Как считается", 176, 307, 156, 31, delegate { ShowCalculation(); });
        page.Controls.AddRange(new Control[] { next, tax, taxRate, note, feedback,
            Theme.Label("Примечание к премии и доплатам", 12, 206, 320, 22, 9, Theme.Muted),
            save, details });
    }

    static NumericUpDown RuleDay(Control page, int x, int y, int value, string label)
    {
        var control = new NumericUpDown { Location = new Point(x, y), Width = 71, Minimum = 0, Maximum = 31,
            Value = value, AccessibleName = label };
        page.Controls.Add(control);
        return control;
    }

    internal string Calculation()
    {
        DateTime period = First(date.Value);
        Month month = data.For(period);
        PayRules rules = data.Rules;
        int days = DateTime.DaysInMonth(period.Year, period.Month);
        int cutoff = Math.Min(month.Cutoff, days);
        decimal[] gross = month.Totals(period, DateTime.Today);
        int holidays = Enumerable.Range(1, days).Select(day => period.AddDays(day - 1))
            .Count(day => month.Included(day) && month.Holiday(day));
        return string.Join(Environment.NewLine, new[] {
            "Ставка  " + Program.Money(month.Rate) + (month.Hourly ? " в час × " + month.Hours + " ч" : " за смену"),
            "Обычная смена  " + Program.Money(month.StandardAmount),
            "В плане " + gross[4] + " смен. Праздничных ×2 — " + holidays + ".",
            "Свою базовую сумму можно задать для каждого дня.", "",
            "Аванс за 1–" + cutoff + " · выплата " + PayRules.DateLabel(rules.Advance(period, month), "dd.MM.yyyy"),
            SplitAmount(gross[0], rules), "",
            (cutoff < days ? "Зарплата за " + (cutoff + 1) + "–" + days : "Зарплата · вне аванса смен нет") +
                " · выплата " + PayRules.DateLabel(rules.Salary(period, month), "dd.MM.yyyy"),
            SplitAmount(gross[1], rules), "",
            "Премия и доплаты · " + rules.BonusDates(period, month),
            SplitAmount(month.BonusAmount, rules), rules.BonusNote, "",
            "Заработано по сегодня  " + Program.Money(rules.Net(gross[2]) + rules.Net(gross[3])),
            "План за месяц с премией  " + Program.Money(rules.Net(gross[0]) + rules.Net(gross[1]) + rules.Net(month.BonusAmount)), "",
            "Промокод · " + rules.PromoDates(period) + " · календарная отметка."
        });
    }

    static string SplitAmount(decimal gross, PayRules rules)
    {
        return rules.DeductTax
            ? Program.Money(gross) + " − " + Program.Money(rules.Tax(gross)) + " (" + rules.TaxPercent + "%) = " + Program.Money(rules.Net(gross))
            : Program.Money(gross) + " · вычет выключен";
    }

    void ShowCalculation()
    {
        using (var box = new Form { ClientSize = new Size(414, 378), FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, BackColor = Theme.Bg })
        {
            box.Controls.Add(Theme.Label(First(date.Value).ToString("MMMM yyyy", Program.Russian), 13, 6, 339, 35, 14, Theme.Text, true));
            var close = Theme.Button("×", 373, 9, 28, 26, delegate { box.Close(); });
            close.DialogResult = DialogResult.Cancel;
            box.CancelButton = close;
            box.Controls.Add(close);
            box.Controls.Add(new TextBox { Location = new Point(13, 47), Size = new Size(388, 316), Multiline = true,
                ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = Theme.Font(9.5f), Text = Calculation() });
            PositionNear(box, Bounds);
            box.ShowDialog(this);
        }
    }

    public void ShowNear(Rectangle widget)
    {
        PositionNear(this, widget);
        Show();
        Activate();
    }

    static void PositionNear(Form panel, Rectangle widget)
    {
        Rectangle area = Screen.FromRectangle(widget).WorkingArea;
        int x = widget.Left - panel.Width - 9;
        if (x < area.Left) x = widget.Right + 9;
        x = Math.Max(area.Left, Math.Min(x, area.Right - panel.Width));
        int y = Math.Max(area.Top, Math.Min(widget.Top, area.Bottom - panel.Height));
        panel.Location = new Point(x, y);
    }
}
