using Microsoft.Extensions.Logging;

namespace Treasury.Application.Behaviors;

/// <summary>Logs del pipeline. El <c>operationId</c> va en el scope, y los montos no se registran.</summary>
internal static partial class RequestLog
{
    public const string Category = "Treasury.Application.Requests";

    [LoggerMessage(1000, LogLevel.Information, "{Request} finished with outcome {Outcome} in {ElapsedMs:0.0} ms")]
    public static partial void RequestHandled(this ILogger logger, string request, string outcome, double elapsedMs);

    [LoggerMessage(1001, LogLevel.Information, "Transfer started from {SourceAccountId} to {TargetAccountId} in {Currency}")]
    public static partial void TransferStarted(this ILogger logger, string sourceAccountId, string targetAccountId, string currency);

    [LoggerMessage(1002, LogLevel.Information, "Transfer completed in {ElapsedMs:0.0} ms")]
    public static partial void TransferCompleted(this ILogger logger, double elapsedMs);

    [LoggerMessage(1003, LogLevel.Information, "Transfer rejected with {Code} in {ElapsedMs:0.0} ms")]
    public static partial void TransferRejected(this ILogger logger, string code, double elapsedMs);

    [LoggerMessage(1004, LogLevel.Information, "Transfer already recorded; returned the original in {ElapsedMs:0.0} ms")]
    public static partial void TransferReplayed(this ILogger logger, double elapsedMs);

    [LoggerMessage(1006, LogLevel.Information, "Another request recorded the same operation first; retrying")]
    public static partial void DuplicateOperationRetried(this ILogger logger);
}
