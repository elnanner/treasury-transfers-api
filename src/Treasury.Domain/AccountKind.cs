namespace Treasury.Domain;

/// <summary>Quién usa la cuenta.</summary>
public enum AccountKind
{
    /// <summary>Se puede consultar y usar en una transferencia.</summary>
    Customer,

    /// <summary>
    /// Cuenta puente de cambio, una por moneda. Es de sistema: solo recibe asientos, y su posición es la suma de ellos.
    /// Su saldo no se actualiza, para que las conversiones no esperen todas por la misma fila.
    /// </summary>
    FxBridge,
}
