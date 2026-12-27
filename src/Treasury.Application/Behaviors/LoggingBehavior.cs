using System.Diagnostics;
using DispatchR.Abstractions.Send;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Application.Diagnostics;
using Treasury.Application.Transfers;
using Treasury.Domain;

namespace Treasury.Application.Behaviors;

/// <summary>
/// Deja un span y el log del resultado de cada caso de uso, para que ningún handler lo repita. Una transferencia tiene
/// sus propios eventos y su contador, y además registra el inicio. Un rechazo de negocio es Information. Los dos
/// conflictos son Warning: un <c>operationId</c> reutilizado señala un bug del cliente o una manipulación, y unas
/// cuentas que no se liberan, algo que las está reteniendo.
/// Es el behavior más externo: cuando llega el resultado, la transacción ya se confirmó y los reintentos ya
/// pasaron. Por eso cada pedido cuenta una vez, con su resultado final, y uno cuyo commit falla no cuenta como completado.
/// Una excepción solo marca el span como fallido y sigue su camino: la registra GlobalExceptionHandler, en la API.
/// </summary>
/// <remarks>
/// La forma <c>IPipelineBehavior&lt;TRequest, ValueTask&lt;TResponse&gt;&gt;</c> es obligatoria: con otra, DispatchR
/// falla al registrar o ignora el behavior en silencio. <c>where TResponse : IResult</c> evita convertir el resultado,
/// que es un struct, en objeto en cada pedido, e impide arrancar si un caso de uso no devuelve <c>Result</c>.
/// </remarks>
public sealed class LoggingBehavior<TRequest, TResponse>(ILoggerFactory loggerFactory, TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
    where TResponse : IResult
{
    private readonly ILogger _logger = loggerFactory.CreateLogger(RequestLog.Category);

    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var operationId = (request as ICommand)?.OperationId;

        using var activity = Telemetry.ActivitySource.StartActivity(requestName);
        activity?.SetTag(Telemetry.OperationIdTag, operationId);

        using var scope = operationId is { } id ? RequestLog.OperationScope(_logger, id) : null;

        var transfer = request as CreateTransferCommand;
        if (transfer is not null)
        {
            _logger.TransferStarted(transfer.SourceAccountId, transfer.TargetAccountId, transfer.Currency);
        }

        var startedAt = timeProvider.GetTimestamp();
        try
        {
            var response = await NextPipeline.Handle(request, cancellationToken);

            var isReplay = response is Result<TransferOutcome> { IsSuccess: true, Value.IsReplay: true };
            var outcome = !response.IsSuccess ? response.Error.Code : isReplay ? "Replayed" : "Completed";
            activity?.SetTag(Telemetry.OutcomeTag, outcome);

            var elapsedMs = timeProvider.GetElapsedTime(startedAt).TotalMilliseconds;
            if (transfer is null)
            {
                _logger.RequestHandled(requestName, outcome, elapsedMs);
            }
            else if (!response.IsSuccess)
            {
                LogRejection(response.Error, elapsedMs);
                Telemetry.CountRejectedTransfer(outcome);
            }
            else if (isReplay)
            {
                _logger.TransferReplayed(elapsedMs);
                Telemetry.CountReplayedTransfer();
            }
            else
            {
                _logger.TransferCompleted(elapsedMs);
                Telemetry.CountCompletedTransfer();
            }

            return response;
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            throw;
        }
    }

    private void LogRejection(Error error, double elapsedMs)
    {
        if (error is IdempotencyKeyReusedError reused)
        {
            _logger.IdempotencyConflict(reused.RecordedTransactionId, elapsedMs);
        }
        else if (error == Errors.ConcurrencyConflict)
        {
            _logger.ConcurrencyConflict(elapsedMs);
        }
        else
        {
            _logger.TransferRejected(error.Code, elapsedMs);
        }
    }
}
