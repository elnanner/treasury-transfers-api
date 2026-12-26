using CsCheck;
using Treasury.Domain;

namespace Treasury.UnitTests.Properties;

/// <summary>
/// Generadores de dinero. Elegir al azar en todo el rango casi nunca da un caso de borde, así que la mitad de las
/// veces se apunta a uno: montos mínimos, montos máximos, y pares monto/fx que caen a los lados de la unidad mínima
/// del destino o del tope de un monto convertido.
/// </summary>
internal static class MoneyGenerators
{
    /// <summary>Tope de un monto en el dominio. Se repite acá a propósito: el test no le pregunta al código qué esperar.</summary>
    public const decimal Cap = 1_000_000_000_000m;

    private const decimal MaxGeneratedAmount = 1_000_000_000m;
    private const long FxScale = 1_000_000;
    private const long MinFxMicros = 1; // 0.000001
    private const long MaxFxMicros = 1_000_000 * FxScale; // 1e6

    public static readonly Gen<Currency> AnyCurrency = Gen.OneOf(Currency.USD, Currency.ARS, Currency.CLP);

    public static decimal Unit(Currency currency) => currency.Decimals == 0 ? 1m : 0.01m;

    /// <summary>Monto positivo con la escala de la moneda, hasta 1e9.</summary>
    public static Gen<decimal> Amount(Currency currency)
    {
        var unit = Unit(currency);
        var max = (long)(MaxGeneratedAmount / unit);

        return Gen.OneOf(
                Gen.Long[1, 200],
                Gen.Long[1, 10_000_000],
                Gen.Long[1, max],
                Gen.Long[max - 200, max])
            .Select(units => units * unit);
    }

    /// <summary>Tipo de cambio entre 0.000001 y 1e6, con hasta 6 decimales.</summary>
    public static readonly Gen<decimal> Fx = Gen.OneOf(
            Gen.Long[MinFxMicros, 2 * FxScale],
            Gen.Long[MinFxMicros, 2_000 * FxScale],
            Gen.Long[MinFxMicros, MaxFxMicros],
            Gen.OneOf(MinFxMicros, FxScale, MaxFxMicros))
        .Select(micros => (decimal)micros / FxScale);

    /// <summary>Par monto (en la moneda origen) y fx hacia la moneda destino.</summary>
    public static Gen<(decimal Amount, decimal Fx)> Conversion(Currency source, Currency target) =>
        Gen.OneOf(
            Gen.Select(Amount(source), Fx),
            Gen.Select(Amount(source), Fx),
            // amount × fx cerca de la unidad mínima del destino.
            Near(Amount(source), Unit(target)),
            // amount × fx cerca del tope. Hace falta un monto de al menos 1e6 para llegar con fx ≤ 1e6.
            Near(Gen.Long[1_000_000, (long)MaxGeneratedAmount].Select(whole => (decimal)whole), Cap));

    private static Gen<(decimal Amount, decimal Fx)> Near(Gen<decimal> amounts, decimal boundary) =>
        Gen.Select(amounts, Gen.Long[-3, 3], (amount, step) =>
        {
            var micros = (long)decimal.Round(boundary / amount * FxScale, 0) + step;
            return (amount, (decimal)Math.Clamp(micros, MinFxMicros, MaxFxMicros) / FxScale);
        });

    /// <summary>
    /// Lo que la conversión debería dar, calculado desde <c>amount × fx</c> sin usar <see cref="Money.ConvertTo"/>:
    /// se cuentan las unidades mínimas enteras que entran en el valor exacto.
    /// </summary>
    public static (decimal Credited, string? Error) Expected(decimal amount, decimal fx, Currency target)
    {
        var unit = Unit(target);
        var credited = Math.Floor(amount * fx / unit) * unit;

        return credited == 0 ? (0, "AMOUNT_TOO_SMALL")
            : credited > Cap ? (0, "INVALID_AMOUNT")
            : (credited, null);
    }
}
