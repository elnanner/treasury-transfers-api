using System.Diagnostics;
using DispatchR.Abstractions.Send;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Application.Diagnostics;
using Treasury.Domain;

namespace Treasury.Application.Behaviors;

/// <summary>
/// Deja un span y un log por caso de uso, para que ningún handler lo repita. Un rechazo de negocio es Information.
/// Las excepciones no se loguean acá: siguen su camino y las registra una sola vez quien las traduce a HTTP.
/// </summary>
/// <remarks>
/// La forma <c>IPipelineBehavior&lt;TRequest, ValueTask&lt;TResponse&gt;&gt;</c> es obligatoria: con otra, DispatchR
/// falla al registrar o ignora el behavior en silencio.
/// </remarks>
public sealed class LoggingBehavior<TRequest, TResponse>(ILoggerFactory loggerFactory, TimeProvider timeProvider)
    : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("Treasury.Application.Requests");

    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var operationId = (request as ICommand)?.OperationId;

        using var activity = Telemetry.ActivitySource.StartActivity(requestName);
        activity?.SetTag(Telemetry.OperationIdTag, operationId);

        using var scope = operationId is null
            ? null
            : _logger.BeginScope(new Dictionary<string, object?> { ["OperationId"] = operationId });

        var startedAt = timeProvider.GetTimestamp();
        try
        {
            var response = await NextPipeline.Handle(request, cancellationToken);

            var outcome = response is IResult { IsSuccess: false } failed ? failed.Error.Code : "Completed";
            activity?.SetTag(Telemetry.OutcomeTag, outcome);
            _logger.RequestHandled(requestName, outcome, timeProvider.GetElapsedTime(startedAt).TotalMilliseconds);

            return response;
        }
        catch (Exception exception)
        {
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            throw;
        }
    }
}
