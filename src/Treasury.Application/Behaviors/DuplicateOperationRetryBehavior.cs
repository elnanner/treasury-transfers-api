using DispatchR.Abstractions.Send;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;

namespace Treasury.Application.Behaviors;

/// <summary>
/// Si otro pedido con el mismo <c>operationId</c> se guardó primero, repite el comando una vez. Va por fuera de la
/// transacción porque PostgreSQL no permite seguir usando una que falló: el reintento abre otra.
/// </summary>
/// <remarks>Todavía nadie lanza <see cref="DuplicateOperationException"/>: falta el índice único por <c>operation_id</c>.</remarks>
public sealed class DuplicateOperationRetryBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork, ILoggerFactory loggerFactory)
    : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
{
    private readonly ILogger _logger = loggerFactory.CreateLogger(RequestLog.Category);

    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await NextPipeline.Handle(request, cancellationToken);
        }
        catch (DuplicateOperationException)
        {
            _logger.DuplicateOperationRetried();
            unitOfWork.ClearTracking();
        }

        return await NextPipeline.Handle(request, cancellationToken);
    }
}
