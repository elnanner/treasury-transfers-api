using System.Globalization;
using Treasury.Domain;

namespace Treasury.UnitTests.Domain;

public class MoneyTests
{
    [Theory]
    [InlineData("100", "USD", "100.00")]
    [InlineData("10000.0000", "USD", "10000.00")] // así vuelve de una columna numeric(19,4)
    [InlineData("0.01", "ARS", "0.01")]
    [InlineData("1000.0000", "CLP", "1000")]
    [InlineData("0", "CLP", "0")]
    public void Of_normalizes_scale_to_currency(string amount, string code, string expected)
    {
        Assert.True(Currency.TryParse(code, out var currency));

        var money = Money.Of(decimal.Parse(amount, CultureInfo.InvariantCulture), currency);

        // Se compara el texto: 100 y 100.00 son iguales como decimal, pero se serializan distinto.
        Assert.Equal(expected, money.Amount.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("10.005", "USD")]
    [InlineData("100.5", "CLP")]
    public void Of_throws_instead_of_silently_truncating(string amount, string code)
    {
        Assert.True(Currency.TryParse(code, out var currency));

        Assert.Throws<ArgumentException>(() => Money.Of(decimal.Parse(amount, CultureInfo.InvariantCulture), currency));
    }

    [Theory]
    [InlineData("10.005", "USD")]
    [InlineData("0.001", "ARS")]
    [InlineData("100.5", "CLP")]
    public void Create_rejects_more_decimals_than_currency_allows(string amount, string code)
    {
        var money = Money.Create(Parse(amount), Currency.FromCode(code));

        Assert.Equal("INVALID_AMOUNT", money.Error.Code);
        Assert.Equal(ErrorKind.Validation, money.Error.Kind);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("-5")]
    [InlineData("1000000000000.01")]
    [InlineData("79228162514264337593543950335")] // decimal.MaxValue
    public void Create_rejects_negative_and_overflowing_amounts(string amount)
    {
        Assert.Equal("INVALID_AMOUNT", Money.Create(Parse(amount), Currency.USD).Error.Code);
        Assert.Equal("INVALID_AMOUNT", Money.CreatePositive(Parse(amount), Currency.USD).Error.Code);
    }

    [Theory]
    [InlineData("0.01", "USD", "0.01")]
    [InlineData("10.000", "USD", "10.00")] // ceros de más: es el mismo valor
    [InlineData("1000000000000", "CLP", "1000000000000")] // el tope es inclusive
    public void CreatePositive_accepts_values_the_currency_can_express(string amount, string code, string expected)
    {
        var money = Money.CreatePositive(Parse(amount), Currency.FromCode(code));

        Assert.Equal(expected, money.Value.Amount.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Create_allows_zero_but_CreatePositive_does_not()
    {
        Assert.True(Money.Create(0m, Currency.USD).IsSuccess);
        Assert.Equal("INVALID_AMOUNT", Money.CreatePositive(0m, Currency.USD).Error.Code);
    }

    [Fact]
    public void Add_and_Subtract_work_and_reject_mixed_currencies()
    {
        var a = Money.Of(0.10m, Currency.USD);
        var b = Money.Of(0.20m, Currency.USD);

        Assert.Equal(Money.Of(0.30m, Currency.USD), a.Add(b));
        Assert.Equal(Money.Of(0.10m, Currency.USD), b.Subtract(a));
        Assert.Throws<InvalidOperationException>(() => a.Add(Money.Of(1m, Currency.ARS)));
        Assert.Throws<InvalidOperationException>(() => a.Subtract(Money.Of(1m, Currency.ARS)));
    }

    [Theory]
    [InlineData("10", "USD", "1000", "ARS", "10000.00")]
    [InlineData("0.01", "USD", "1000", "CLP", "10")]
    [InlineData("100", "CLP", "0.001052", "USD", "0.10")]
    public void ConvertTo_applies_fx_exactly_when_it_fits(string amount, string source, string fx, string target, string expected)
    {
        var converted = Money.Of(Parse(amount), Currency.FromCode(source)).ConvertTo(Currency.FromCode(target), Parse(fx));

        Assert.Equal(target, converted.Value.Currency.Code);
        Assert.Equal(expected, converted.Value.Amount.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("1.00", "950.7", "CLP", "950")]
    [InlineData("1.00", "1.239", "ARS", "1.23")]
    [InlineData("1.00", "0.999999", "ARS", "0.99")]
    public void ConvertTo_truncates_toward_zero_never_rounds_up(string amount, string fx, string target, string expected)
    {
        var converted = Money.Of(Parse(amount), Currency.USD).ConvertTo(Currency.FromCode(target), Parse(fx));

        Assert.Equal(expected, converted.Value.Amount.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("0.01", "0.5", "CLP")] // medio peso chileno
    [InlineData("0.01", "0.999999", "ARS")] // casi un centavo
    public void ConvertTo_returns_AMOUNT_TOO_SMALL_when_truncates_to_zero(string amount, string fx, string target)
    {
        var converted = Money.Of(Parse(amount), Currency.USD).ConvertTo(Currency.FromCode(target), Parse(fx));

        Assert.Equal(("AMOUNT_TOO_SMALL", ErrorKind.Unprocessable), (converted.Error.Code, converted.Error.Kind));
    }

    // El producto no entra ni en decimal (máximo 7,9e28).
    [Theory]
    [InlineData("100", "5000000000000000000000000000")]
    [InlineData("2", "79228162514264337593543950335")] // decimal.MaxValue
    public void ConvertTo_does_not_throw_on_overflow(string amount, string fx)
    {
        var converted = Money.Of(Parse(amount), Currency.USD).ConvertTo(Currency.ARS, Parse(fx));

        Assert.Equal(("INVALID_AMOUNT", ErrorKind.Validation), (converted.Error.Code, converted.Error.Kind));
        Assert.Contains("converted amount", converted.Error.Message, StringComparison.Ordinal);
    }

    // decimal lo puede representar, pero está muy por encima del tope.
    [Fact]
    public void ConvertTo_with_absurd_fx_returns_error_instead_of_overflowing()
    {
        var converted = Money.Of(1m, Currency.USD).ConvertTo(Currency.ARS, Parse("5000000000000000000000000000"));

        Assert.Equal("INVALID_AMOUNT", converted.Error.Code);
    }

    [Theory]
    [InlineData("1000000000000", "ARS", true)]
    [InlineData("1000000000000.01", "ARS", false)]
    [InlineData("1000000000000", "CLP", true)]
    [InlineData("1000000000001", "CLP", false)]
    public void ConvertTo_accepts_the_maximum_and_rejects_the_next_value(string amount, string code, bool accepted)
    {
        var currency = Currency.FromCode(code);

        // Con fx 1 el resultado es el mismo número. Of no tiene tope: es para valores confiables.
        var converted = Money.Of(Parse(amount), currency).ConvertTo(currency, 1m);

        Assert.Equal(accepted, converted.IsSuccess);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void ConvertTo_rejects_non_positive_fx(string fx)
    {
        var money = Money.Of(1m, Currency.USD);

        Assert.Throws<ArgumentOutOfRangeException>(() => money.ConvertTo(Currency.ARS, Parse(fx)));
    }

    [Theory]
    [InlineData("500.01", true)]
    [InlineData("500.00", true)]
    [InlineData("499.99", false)]
    public void IsGreaterThanOrEqualTo_includes_the_edge(string balance, bool expected) =>
        Assert.Equal(expected, Money.Of(Parse(balance), Currency.USD).IsGreaterThanOrEqualTo(Money.Of(500m, Currency.USD)));

    [Fact]
    public void Comparing_different_currencies_is_a_bug() =>
        Assert.Throws<InvalidOperationException>(
            () => Money.Of(1000m, Currency.ARS).IsGreaterThanOrEqualTo(Money.Of(1m, Currency.USD)));

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void Currency_TryParse_accepts_only_exact_uppercase_known_codes()
    {
        Assert.True(Currency.TryParse("USD", out var usd));
        Assert.Equal(2, usd.Decimals);
        Assert.True(Currency.TryParse("CLP", out var clp));
        Assert.Equal(0, clp.Decimals);
        Assert.False(Currency.TryParse("usd", out _));
        Assert.False(Currency.TryParse("EUR", out _));
        Assert.False(Currency.TryParse("", out _));
        Assert.False(Currency.TryParse(null, out _));
    }
}
