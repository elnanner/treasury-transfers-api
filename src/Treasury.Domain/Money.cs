using System.Globalization;

namespace Treasury.Domain;

/// <summary>Dinero = <see cref="decimal"/> + moneda. Nunca <c>double</c>: 0.1 + 0.2 no da 0.3 y en tesorería eso es un descuadre.</summary>
public readonly record struct Money
{
    // Tope defensivo para lo que pide un cliente y para lo que resulta de una conversión: lejos de cualquier operación
    // real y del límite de las columnas. No limita los saldos, que se crean con Of.
    private const decimal MaxAmount = 1_000_000_000_000m;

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

    /// <summary>
    /// Crea dinero a partir de un valor que manda un cliente: entre cero y un billón, con los decimales de la moneda.
    /// Si trae de más se rechaza, no se redondea: no sabemos qué quiso pedir.
    /// </summary>
    public static Result<Money> Create(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);

        return amount is >= 0 and <= MaxAmount && decimal.Round(amount, currency.Decimals) == amount
            ? Of(amount, currency)
            : Errors.InvalidAmount(currency, MaxAmount);
    }

    /// <summary>Como <see cref="Create"/>, pero además mayor que cero: lo que se puede transferir.</summary>
    public static Result<Money> CreatePositive(decimal amount, Currency currency)
    {
        var money = Create(amount, currency);

        return money.IsSuccess && money.Value.Amount == 0 ? Errors.InvalidAmount(currency, MaxAmount) : money;
    }

    public Money Add(Money other) => new(Amount + SameCurrency(other).Amount, Currency);

    public Money Subtract(Money other) => new(Amount - SameCurrency(other).Amount, Currency);

    public bool IsGreaterThanOrEqualTo(Money other) => Amount >= SameCurrency(other).Amount;

    /// <summary>
    /// Convierte a otra moneda: <paramref name="fxRate"/> son unidades de destino por 1 de origen. Trunca hacia cero a
    /// los decimales del destino, así nunca se acredita más que el valor exacto. Se rechaza un resultado que trunca a
    /// cero (<c>AMOUNT_TOO_SMALL</c>) o que supera el tope de un monto (<c>INVALID_AMOUNT</c>).
    /// </summary>
    public Result<Money> ConvertTo(Currency target, decimal fxRate)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fxRate);

        decimal converted;
        try
        {
            converted = decimal.Round(Amount * fxRate, target.Decimals, MidpointRounding.ToZero);
        }
        catch (OverflowException)
        {
            // El producto no entra ni en decimal: con más razón supera el tope.
            return Errors.InvalidConvertedAmount(target, MaxAmount);
        }

        // Debitar sin acreditar nada sería quedarse con la plata del cliente.
        if (converted <= 0)
        {
            return Errors.AmountTooSmall(target);
        }

        return converted <= MaxAmount ? Of(converted, target) : Errors.InvalidConvertedAmount(target, MaxAmount);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Amount} {Currency}");

    // Sumar o comparar USD con ARS es un bug de quien llama, no un rechazo de negocio: ese lo decide Account antes de operar.
    private Money SameCurrency(Money other) =>
        other.Currency == Currency
            ? other
            : throw new InvalidOperationException($"Cannot operate {Currency} with {other.Currency}.");
}
