using Microsoft.Extensions.Logging;

namespace Treasury.Application.Behaviors;

/// <summary>Logs del pipeline. El <c>operationId</c> va en el scope, y los montos no se registran.</summary>
internal static partial class RequestLog
{
    public const string Category = "Treasury.Application.Requests";

    // Con un Dictionary como estado, el Message del scope sería el nombre del tipo.
    public static readonly Func<ILogger, Guid, IDisposable?> OperationScope =
        LoggerMessage.DefineScope<Guid>("OperationId: {OperationId}");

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

    [LoggerMessage(1005, LogLevel.Warning, "operationId already used by tx-{TransactionId} for a different request; rejected in {ElapsedMs:0.0} ms")]
    public static partial void IdempotencyConflict(this ILogger logger, Guid transactionId, double elapsedMs);

    [LoggerMessage(1006, LogLevel.Information, "Another request recorded the same operation first; retrying")]
    public static partial void DuplicateOperationRetried(this ILogger logger);

    [LoggerMessage(1013, LogLevel.Warning, "Rolled back by a deadlock or serialization conflict; retry {Retry} of {MaxRetries}")]
    public static partial void ConcurrencyConflictRetried(this ILogger logger, int retry, int maxRetries);

    [LoggerMessage(1014, LogLevel.Warning, "Transfer gave up because of concurrent transactions on the same accounts, in {ElapsedMs:0.0} ms")]
    public static partial void ConcurrencyConflict(this ILogger logger, double elapsedMs);
}
