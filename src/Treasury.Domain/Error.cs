namespace Treasury.Domain;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
    Unprocessable,
}

/// <summary>Error de negocio esperado (no es una excepción). <c>Code</c> es el contrato estable; <c>Message</c> es para personas.</summary>
public sealed record Error(string Code, string Message, ErrorKind Kind);
