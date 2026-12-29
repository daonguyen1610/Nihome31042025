using NihomeBackend.Models;

namespace NihomeBackend.Services;

/// <summary>
/// Converts a stored amount from the record's currency to the currency the
/// system is currently displaying. Records keep their own currency; only
/// aggregate totals, filters and ordering need the conversion on the server.
/// </summary>
public static class MoneyDisplay
{
    public static decimal Convert(decimal amount, string? fromCurrency, string toCurrency, decimal usdVndRate) =>
        DisplaySettings.NormalizeCurrencyOrDefault(fromCurrency) == DisplaySettings.NormalizeCurrencyOrDefault(toCurrency)
            ? amount
            : Math.Round(ConvertExact(amount, fromCurrency, toCurrency, usdVndRate), 0, MidpointRounding.AwayFromZero);

    /// <summary>The conversion without rounding, for a unit price that is still to be multiplied.</summary>
    public static decimal ConvertExact(decimal amount, string? fromCurrency, string toCurrency, decimal usdVndRate)
    {
        var from = DisplaySettings.NormalizeCurrencyOrDefault(fromCurrency);
        var to = DisplaySettings.NormalizeCurrencyOrDefault(toCurrency);
        if (from == to) return amount;

        var rate = usdVndRate > 0 ? usdVndRate : SiteSettings.DefaultUsdVndRate;
        return to == "USD" ? amount / rate : amount * rate;
    }
}
