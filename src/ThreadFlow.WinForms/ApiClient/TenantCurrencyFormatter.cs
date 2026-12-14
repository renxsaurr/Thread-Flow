using System.Globalization;

namespace ThreadFlow.WinForms.ApiClient;

public static class TenantCurrencyFormatter
{
    private static string _currencyCode = "PHP";
    private static CultureInfo _culture = PhpCulture();

    public static string CurrencyCode => _currencyCode;
    public static CultureInfo Culture => _culture;

    /// <summary>The sign shown in the amount column heading, for example ₱.</summary>
    public static string Symbol => _culture.NumberFormat.CurrencySymbol;

    public static void SetCurrencyCode(string? currencyCode)
    {
        var code = currencyCode?.Trim().ToUpperInvariant();
        (_currencyCode, _culture) = code switch
        {
            "USD" => ("USD", CultureInfo.GetCultureInfo("en-US")),
            _ => ("PHP", PhpCulture())
        };
    }

    /// <summary>
    /// Philippine peso amounts always read the same way: the peso sign, a grouping separator
    /// and two decimal places, for example ₱1,234.50.
    /// </summary>
    private static CultureInfo PhpCulture()
    {
        var culture = (CultureInfo)CultureInfo.GetCultureInfo("en-PH").Clone();
        var numbers = culture.NumberFormat;
        numbers.CurrencySymbol = "₱";
        numbers.CurrencyDecimalDigits = 2;
        numbers.CurrencyPositivePattern = 0;
        numbers.CurrencyNegativePattern = 1;
        numbers.CurrencyGroupSeparator = ",";
        numbers.CurrencyDecimalSeparator = ".";
        return culture;
    }

    public static string Format(decimal amount) => amount.ToString("C2", _culture);
    public static string FormatNumber(decimal amount) => amount.ToString("N2", _culture);

    public static string FormatPercent(decimal value) =>
        value.ToString("0.####", _culture) + "%";

    /// <summary>
    /// A pay rule's rate, shown by its calculation type: an amount in pesos for fixed and
    /// per-overtime-hour rules, a percentage for percent rules, and a plain amount otherwise.
    /// </summary>
    public static string FormatRuleRate(decimal rate, string? calculationType) => calculationType switch
    {
        "FixedAmount" => Format(rate),
        "PerOvertimeHour" => Format(rate) + " per OT hour",
        "PercentOfGross" or "PercentOfBasic" => FormatPercent(rate),
        _ => Format(rate)
    };

    public static string FieldLabel(string label) => $"{label} ({_currencyCode})";

    public static void ConfigureCurrencyColumn(DataGridView grid, string propertyName)
    {
        if (!grid.Columns.Contains(propertyName))
            return;

        var style = grid.Columns[propertyName]!.DefaultCellStyle;
        style.Format = "C2";
        style.FormatProvider = _culture;
    }
}
