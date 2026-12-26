using System.Globalization;

namespace Treasury.Domain;

/// <summary>Dinero = <see cref="decimal"/> + moneda. Nunca <c>double</c>: 0.1 + 0.2 no da 0.3 y en tesorería eso es un descuadre.</summary>
public readonly record struct Money
{
    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    /// <summary>
    /// Crea dinero a partir de un valor confiable (la base, el seed), con la escala exacta de su moneda.
    /// Si trae más decimales que la moneda lanza una excepción: truncar en silencio haría desaparecer centavos.
    /// </summary>
    public static Money Of(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);

        var rounded = decimal.Round(amount, currency.Decimals, MidpointRounding.ToZero);
        if (rounded != amount)
        {
            throw new ArgumentException($"Amount has more decimals than {currency.Code} allows ({currency.Decimals}).", nameof(amount));
        }

        // Sumar un cero con la escala de la moneda completa los decimales que falten: 100 pasa a ser 100.00.
        return new Money(rounded + new decimal(0, 0, 0, false, currency.Decimals), currency);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Amount} {Currency}");
}
