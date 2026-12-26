using System.Globalization;
using CsCheck;
using Treasury.Domain;
using Xunit.Abstractions;
using static Treasury.UnitTests.Properties.MoneyGenerators;

namespace Treasury.UnitTests.Properties;

public class MoneyProperties(ITestOutputHelper output)
{
    private static readonly Gen<(Currency Source, Currency Target, decimal Amount, decimal Fx)> Conversions =
        Gen.Select(AnyCurrency, AnyCurrency).SelectMany((source, target) =>
            Conversion(source, target).Select(c => (source, target, c.Amount, c.Fx)));

    [Fact]
    public void Create_then_format_roundtrips()
    {
        // Además de los montos habituales, los de al lado del tope que acepta Create.
        var gen = AnyCurrency.SelectMany(currency => Gen.OneOf(
                Amount(currency),
                Gen.Long[0, 200].Select(units => Cap - units * Unit(currency)))
            .Select(amount => (currency, amount)));

        SeededCheck.Sample(gen, sample =>
        {
            var (currency, amount) = sample;
            var money = Money.Create(amount, currency).Value;

            var text = money.Amount.ToString(CultureInfo.InvariantCulture);
            var parsed = decimal.Parse(text, CultureInfo.InvariantCulture);

            Assert.Equal(amount, parsed);
            Assert.Equal(currency.Decimals, parsed.Scale);
            Assert.Equal(money, Money.Of(parsed, currency));
        });
    }

    [Fact]
    public void Add_then_Subtract_is_identity()
    {
        var gen = AnyCurrency.SelectMany(currency =>
            Gen.Select(Amount(currency), Amount(currency), (a, b) => (currency, a, b)));

        SeededCheck.Sample(gen, sample =>
        {
            var (currency, a, b) = sample;
            var first = Money.Of(a, currency);
            var second = Money.Of(b, currency);

            var sum = first.Add(second);

            Assert.Equal(a + b, sum.Amount);
            Assert.Equal(first, sum.Subtract(second));
        });
    }

    [Fact]
    public void ConvertTo_never_exceeds_exact_value()
    {
        var outcomes = new Dictionary<string, int>();

        SeededCheck.Sample(Conversions, sample =>
        {
            var (source, target, amount, fx) = sample;
            var exact = amount * fx;
            var (credited, error) = Expected(amount, fx, target);

            var result = Money.Of(amount, source).ConvertTo(target, fx);

            Count(outcomes, error ?? "OK");
            if (error is not null)
            {
                Assert.False(result.IsSuccess);
                Assert.Equal(error, result.Error.Code);
                return;
            }

            var converted = result.Value.Amount;
            Assert.True(converted <= exact, $"credited {converted} exceeds the exact value {exact}");
            Assert.True(exact - converted < Unit(target), $"credited {converted} loses a whole unit of {exact}");
            Assert.Equal(credited, converted);
        });

        AssertAllAppeared(outcomes, "OK", "AMOUNT_TOO_SMALL", "INVALID_AMOUNT");
    }

    [Fact]
    public void ConvertTo_result_has_target_scale()
    {
        var successes = 0;

        SeededCheck.Sample(Conversions, sample =>
        {
            var (source, target, amount, fx) = sample;

            var result = Money.Of(amount, source).ConvertTo(target, fx);

            // Qué se rechaza y con qué código lo prueba la propiedad de arriba.
            if (result.IsSuccess)
            {
                successes++;
                Assert.Equal(target, result.Value.Currency);
                Assert.Equal(target.Decimals, result.Value.Amount.Scale);
            }
        });

        Assert.True(successes > 0, "No conversion succeeded: the property checked nothing.");
    }

    private static void Count(Dictionary<string, int> outcomes, string outcome) =>
        outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;

    // Una propiedad que solo ve éxitos no prueba los rechazos: si un generador deja de producirlos, el test falla.
    private void AssertAllAppeared(Dictionary<string, int> outcomes, params string[] expected)
    {
        output.WriteLine(string.Join(", ", outcomes.OrderBy(o => o.Key).Select(o => $"{o.Key}: {o.Value}")));

        Assert.All(expected, outcome => Assert.True(
            outcomes.GetValueOrDefault(outcome) >= 50, $"Too few cases of {outcome}: {outcomes.GetValueOrDefault(outcome)}"));
    }
}
