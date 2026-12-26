using Microsoft.Extensions.Logging;

namespace Treasury.Application.Behaviors;

internal static partial class RequestLog
{
    [LoggerMessage(1000, LogLevel.Information, "{Request} finished with outcome {Outcome} in {ElapsedMs:0.0} ms")]
    public static partial void RequestHandled(this ILogger logger, string request, string outcome, double elapsedMs);
}
