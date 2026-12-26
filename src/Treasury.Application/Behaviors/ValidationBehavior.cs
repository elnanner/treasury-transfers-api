using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Behaviors;

/// <summary>Rechaza un comando mal formado antes de abrir una transacción o consultar la base.</summary>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
    where TResponse : IResult<TResponse>
{
    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        if (request is ICommand command && command.Validate() is { IsSuccess: false } invalid)
        {
            return ValueTask.FromResult(TResponse.Failure(invalid.Error));
        }

        return NextPipeline.Handle(request, cancellationToken);
    }
}
