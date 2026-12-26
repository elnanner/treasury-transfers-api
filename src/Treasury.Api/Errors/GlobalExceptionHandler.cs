using Microsoft.AspNetCore.Diagnostics;

namespace Treasury.Api.Errors;

/// <summary>
/// Convierte cualquier excepción no controlada en un 500 genérico, igual en todos los entornos. Es el único lugar que
/// la registra: el detalle queda en el log y nunca en la respuesta. Un pedido que el servidor rechaza al leerlo (por
/// ejemplo, por tamaño) no es una falla nuestra: conserva su status.
/// </summary>
internal sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ErrorBody body;
        if (exception is BadHttpRequestException badRequest)
        {
            httpContext.Response.StatusCode = badRequest.StatusCode;
            body = RequestErrors.Refuse(httpContext, badRequest.StatusCode);
        }
        else
        {
            LogUnhandledException(exception, httpContext.Request.Method, httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            body = ErrorBody.ForCurrentRequest("INTERNAL_ERROR", "An unexpected error occurred.");
        }

        await httpContext.Response.WriteAsJsonAsync(body, cancellationToken);

        // true: el middleware da la excepción por atendida y no agrega su propio log.
        return true;
    }

    [LoggerMessage(1007, LogLevel.Error, "Unhandled exception in {Method} {Path}")]
    private partial void LogUnhandledException(Exception exception, string method, string path);
}
