namespace Treasury.Domain;

/// <summary>Catálogo de errores de negocio.</summary>
public static class Errors
{
    public static Error AccountNotFound(string id) =>
        new("ACCOUNT_NOT_FOUND", $"Account '{id}' does not exist.", ErrorKind.NotFound);
}
