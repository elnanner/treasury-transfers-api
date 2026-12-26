namespace Treasury.Api.Errors;

/// <summary>Cuerpo de todas las respuestas de error.</summary>
public sealed record ErrorBody(string Code, string Message);
