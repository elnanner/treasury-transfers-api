using System.Diagnostics.CodeAnalysis;

namespace Treasury.Domain;

/// <summary>Moneda soportada, con la cantidad de decimales que admite (USD y ARS: 2, CLP: 0).</summary>
public sealed record Currency
{
    public static readonly Currency USD = new("USD", 2);
    public static readonly Currency ARS = new("ARS", 2);
    public static readonly Currency CLP = new("CLP", 0);

    private static readonly Dictionary<string, Currency> Known =
        new[] { USD, ARS, CLP }.ToDictionary(c => c.Code, StringComparer.Ordinal);

    private Currency(string code, byte decimals)
    {
        Code = code;
        Decimals = decimals;
    }

    public string Code { get; }

    public byte Decimals { get; }

    /// <summary>Solo códigos exactos en mayúsculas: "usd" no se acepta, porque no adivinamos la intención del cliente.</summary>
    public static bool TryParse(string? code, [NotNullWhen(true)] out Currency? currency)
    {
        currency = null;
        return code is not null && Known.TryGetValue(code, out currency);
    }

    /// <summary>Para códigos que ya deberían ser válidos (los de la base): uno desconocido es un dato corrupto, no un error de negocio.</summary>
    public static Currency FromCode(string code) =>
        TryParse(code, out var currency) ? currency : throw new ArgumentException($"Unknown currency '{code}'.", nameof(code));

    public override string ToString() => Code;
}
