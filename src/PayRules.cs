using System;
using System.Runtime.Serialization;

[DataContract]
sealed class PayRules
{
    [DataMember] public int AdvanceDay, SalaryDay, BonusStart, BonusEnd, PromoStart, PromoEnd;
    [DataMember] public bool SalaryNextMonth = true, DeductTax;
    [DataMember] public decimal TaxPercent;
    [DataMember] public string BonusNote = "";

    public static DateTime OnDay(DateTime month, int day)
    {
        return new DateTime(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    public DateTime? Advance(DateTime period, Month month)
    {
        return month.Advance ?? (AdvanceDay > 0 ? (DateTime?)OnDay(period, AdvanceDay) : null);
    }

    public DateTime? Salary(DateTime period, Month month)
    {
        return month.Salary ?? (SalaryDay > 0 ? (DateTime?)OnDay(SalaryNextMonth ? period.AddMonths(1) : period, SalaryDay) : null);
    }

    public static string DateLabel(DateTime? date, string format = "dd.MM")
    {
        return date.HasValue ? date.Value.ToString(format) : "—";
    }

    public string BonusDates(DateTime period, Month month)
    {
        return month.Bonus.HasValue ? month.Bonus.Value.ToString("dd.MM") : Range(period, BonusStart, BonusEnd);
    }

    public string PromoDates(DateTime period) { return Range(period, PromoStart, PromoEnd); }

    static string Range(DateTime month, int start, int end)
    {
        if (start == 0) return "—";
        DateTime a = OnDay(month, start), b = OnDay(month, Math.Max(start, end));
        return a == b ? b.ToString("dd.MM") : a.ToString("dd") + "–" + b.ToString("dd.MM");
    }

    public decimal Tax(decimal gross)
    {
        return DeductTax ? decimal.Round(gross * TaxPercent / 100m, 2, MidpointRounding.AwayFromZero) : 0m;
    }

    public decimal Net(decimal gross) { return gross - Tax(gross); }
}
