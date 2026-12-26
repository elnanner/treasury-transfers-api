namespace Treasury.Api.Errors;

/// <summary>
/// Errores del pedido HTTP, que ocurren antes de llegar a un caso de uso: ruta, método, formato o tamaño. Mantienen su
/// status y responden con el mismo cuerpo que los de negocio.
/// </summary>
internal static partial class RequestErrors
{
    /// <summary>Arma el cuerpo y registra el rechazo, para que su <c>traceId</c> se encuentre en los logs.</summary>
    public static ErrorBody Refuse(HttpContext context, int statusCode)
    {
        var (code, message) = statusCode switch
        {
            StatusCodes.Status404NotFound => ("ROUTE_NOT_FOUND", "There is no resource at this path."),
            StatusCodes.Status405MethodNotAllowed => ("METHOD_NOT_ALLOWED", "This path does not accept the HTTP method. See the Allow header."),
            StatusCodes.Status413PayloadTooLarge => ("PAYLOAD_TOO_LARGE", "The request body is too large."),
            StatusCodes.Status415UnsupportedMediaType => ("UNSUPPORTED_MEDIA_TYPE", "The request body must be sent as application/json."),
            _ => ("INVALID_REQUEST", "The request could not be read: the body is missing, is not valid JSON, or has a field with the wrong type or out of range."),
        };

        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RequestErrors).FullName!);
        LogRequestRefused(logger, context.Request.Method, context.Request.Path, statusCode, code);

        return ErrorBody.ForCurrentRequest(code, message);
    }

    [LoggerMessage(1012, LogLevel.Information, "Request refused: {Method} {Path} answered {StatusCode} {Code}")]
    private static partial void LogRequestRefused(ILogger logger, string method, string path, int statusCode, string code);
}
