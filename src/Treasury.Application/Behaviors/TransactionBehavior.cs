using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Behaviors;

/// <summary>
/// Ejecuta cada comando dentro de una transacción: saldos y ledger se guardan juntos o no se guarda nada. Solo confirma
/// un resultado exitoso; un rechazo o una excepción salen sin <c>Commit</c>, y descartar la transacción deshace todo.
/// </summary>
public sealed class TransactionBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
    where TResponse : IResult
{
    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        // "Solo comandos" se decide acá: como restricción genérica, DispatchR falla al registrar las consultas.
        if (request is not ICommand)
        {
            return await NextPipeline.Handle(request, cancellationToken);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var response = await NextPipeline.Handle(request, cancellationToken);
        if (response.IsSuccess)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return response;
    }
}
