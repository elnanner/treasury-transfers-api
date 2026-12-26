using DispatchR;
using DispatchR.Abstractions.Send;
using DispatchR.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Application.Behaviors;
using Treasury.Domain;
using Treasury.UnitTests.Fakes;

namespace Treasury.UnitTests.Application;

/// <summary>
/// Fija lo que esperamos de DispatchR con behaviors de prueba: corren, en el orden pedido y sin esconder excepciones.
/// </summary>
public sealed class MediatorPipelineTests : IDisposable
{
    private static readonly Guid OperationId = Guid.Parse("7b9f2a52-3f0e-4c3a-9d5e-0a5f4f3c2b11");

    private readonly RecordingLoggerProvider _logs = new();
    private readonly ServiceProvider _provider;

    public MediatorPipelineTests()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_logs));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<List<string>>();
        services.AddDispatchR(options =>
        {
            options.Assemblies.Add(typeof(LoggingBehavior<,>).Assembly);
            options.Assemblies.Add(typeof(MediatorPipelineTests).Assembly);
            options.RegisterPipelines = true;
            options.RegisterNotifications = false;
            options.PipelineOrder = [typeof(LoggingBehavior<,>), typeof(OuterBehavior<,>), typeof(InnerBehavior<,>)];
            options.IncludeHandlers = [typeof(ProbeCommandHandler), typeof(ProbeQueryHandler)];
        });
        _provider = services.BuildServiceProvider(validateScopes: true);
    }

    public void Dispose() => _provider.Dispose();

    [Fact]
    public async Task Behaviors_run_in_the_configured_order_for_commands()
    {
        using var scope = _provider.CreateScope();

        await Send(scope, new ProbeCommand(OperationId, Fail: false));

        Assert.Equal(
            ["outer-in", "inner-in", "handler", "inner-out", "outer-out"],
            scope.ServiceProvider.GetRequiredService<List<string>>());
    }

    [Fact]
    public async Task A_behavior_can_skip_queries()
    {
        using var scope = _provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new ProbeQuery(), CancellationToken.None);

        Assert.Equal(["outer-in", "handler", "outer-out"], scope.ServiceProvider.GetRequiredService<List<string>>());
    }

    [Fact]
    public async Task Handler_exception_crosses_the_behaviors_with_its_original_type()
    {
        using var scope = _provider.CreateScope();

        await Assert.ThrowsAsync<ProbeException>(() => Send(scope, new ProbeCommand(OperationId, Fail: true)).AsTask());
    }

    [Fact]
    public async Task Command_logs_carry_the_operation_id_as_scope()
    {
        using var scope = _provider.CreateScope();

        await Send(scope, new ProbeCommand(OperationId, Fail: false));

        var fromHandler = Assert.Single(_logs.Entries, e => e.EventId.Id == ProbeCommandHandler.EventId);
        Assert.Equal(OperationId, fromHandler.Scope["OperationId"]);
    }

    private static ValueTask<Result<string>> Send(IServiceScope scope, ProbeCommand command) =>
        scope.ServiceProvider.GetRequiredService<IMediator>().Send(command, CancellationToken.None);
}

public sealed class ProbeException : Exception;

public sealed record ProbeCommand(Guid OperationId, bool Fail) : IRequest<ProbeCommand, ValueTask<Result<string>>>, ICommand;

public sealed record ProbeQuery : IRequest<ProbeQuery, ValueTask<Result<string>>>;

public sealed partial class ProbeCommandHandler(List<string> steps, ILogger<ProbeCommandHandler> logger)
    : IRequestHandler<ProbeCommand, ValueTask<Result<string>>>
{
    public const int EventId = 9001;

    public async ValueTask<Result<string>> Handle(ProbeCommand request, CancellationToken cancellationToken)
    {
        await Task.Yield();
        steps.Add("handler");
        LogHandled();
        return request.Fail ? throw new ProbeException() : "ok";
    }

    [LoggerMessage(EventId, LogLevel.Information, "Probe handled")]
    private partial void LogHandled();
}

public sealed class ProbeQueryHandler(List<string> steps) : IRequestHandler<ProbeQuery, ValueTask<Result<string>>>
{
    public ValueTask<Result<string>> Handle(ProbeQuery request, CancellationToken cancellationToken)
    {
        steps.Add("handler");
        return ValueTask.FromResult<Result<string>>("ok");
    }
}

public sealed class OuterBehavior<TRequest, TResponse>(List<string> steps) : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
{
    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        steps.Add("outer-in");
        var response = await NextPipeline.Handle(request, cancellationToken);
        steps.Add("outer-out");
        return response;
    }
}

public sealed class InnerBehavior<TRequest, TResponse>(List<string> steps) : IPipelineBehavior<TRequest, ValueTask<TResponse>>
    where TRequest : class, IRequest<TRequest, ValueTask<TResponse>>
{
    public required IRequestHandler<TRequest, ValueTask<TResponse>> NextPipeline { get; set; }

    public async ValueTask<TResponse> Handle(TRequest request, CancellationToken cancellationToken)
    {
        // "Solo comandos" se decide acá: como restricción genérica (where TRequest : ICommand) rompe el registro.
        if (request is not ICommand)
        {
            return await NextPipeline.Handle(request, cancellationToken);
        }

        steps.Add("inner-in");
        var response = await NextPipeline.Handle(request, cancellationToken);
        steps.Add("inner-out");
        return response;
    }
}
