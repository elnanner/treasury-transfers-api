using DispatchR.Abstractions.Send;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Behaviors;

/// <summary>
/// Repite un comando que la base deshizo por un conflicto con otro. Es seguro: no quedó nada guardado. Si el conflicto
/// sigue, o si se agotó la espera por una cuenta, responde <c>CONCURRENCY_CONFLICT</c>. Va por fuera de la transacción,
/// para que cada intento abra una nueva, y del reintento por duplicado, para que cada intento tenga el suyo.
/// </summary>
/// <remarks>Reintenta sin pausa: lo primero que hace cada intento es ponerse en la fila de las cuentas.</remarks>
public sealed class ConcurrencyRetryBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork, ILoggerFactory loggerFactory)
    : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
    where TResponse : IResult<TResponse>
{
    private const int MaxRetries = 3;

    private readonly ILogger _logger = loggerFactory.CreateLogger(RequestLog.Category);

    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        for (var retry = 1; ; retry++)
        {
            try
            {
                return await NextPipeline.Handle(request, cancellationToken);
            }
            catch (ConcurrencyConflictException conflict)
            {
                if (!conflict.CanRetry || retry > MaxRetries)
                {
                    return TResponse.Failure(Errors.ConcurrencyConflict);
                }

                _logger.ConcurrencyConflictRetried(retry, MaxRetries);
                // Sin esto, el intento siguiente usaría los saldos que leyó este.
                unitOfWork.ClearTracking();
            }
        }
    }
}
