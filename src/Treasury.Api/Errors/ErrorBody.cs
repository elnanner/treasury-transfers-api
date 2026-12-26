using System.Diagnostics;

namespace Treasury.Api.Errors;

/// <summary>Cuerpo de todas las respuestas de error. Con el <c>TraceId</c> se encuentran los logs y la traza del pedido.</summary>
public sealed record ErrorBody(string Code, string Message, string? TraceId)
{
    public static ErrorBody ForCurrentRequest(string code, string message) =>
        new(code, message, Activity.Current?.TraceId.ToString());
}
