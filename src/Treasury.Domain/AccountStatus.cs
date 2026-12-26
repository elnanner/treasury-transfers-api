namespace Treasury.Domain;

/// <summary>Si la cuenta puede mover dinero.</summary>
public enum AccountStatus
{
    Active,

    /// <summary>Congelada, por ejemplo por compliance: no puede debitar ni recibir. Se puede consultar.</summary>
    Frozen,
}
