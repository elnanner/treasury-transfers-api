using DispatchR;
using DispatchR.Abstractions.Send;
using DispatchR.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Application;

/// <summary>
/// Fija lo que esperamos de DispatchR con behaviors de prueba: corren, en el orden pedido y sin esconder excepciones.
/// Los behaviors reales se prueban en <see cref="TransferPipelineTests"/>, con el registro de producción.
/// </summary>
public sealed class MediatorPipelineTests : IDisposable
{
    private static readonly Guid OperationId = Guid.Parse("7b9f2a52-3f0e-4c3a-9d5e-0a5f4f3c2b11");

    private readonly ServiceProvider _provider;

    public MediatorPipelineTests()
    {
        var services = new ServiceCollection();
        services.AddScoped<List<string>>();
        services.AddDispatchR(options =>
        {
            options.Assemblies.Add(typeof(MediatorPipelineTests).Assembly);
            options.RegisterPipelines = true;
            options.RegisterNotifications = false;
            options.PipelineOrder = [typeof(OuterBehavior<,>), typeof(InnerBehavior<,>)];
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

    private static ValueTask<Result<string>> Send(IServiceScope scope, ProbeCommand command) =>
        scope.ServiceProvider.GetRequiredService<IMediator>().Send(command, CancellationToken.None);
}

public sealed class ProbeException : Exception;

public sealed record ProbeCommand(Guid OperationId, bool Fail) : IRequest<ProbeCommand, ValueTask<Result<string>>>, ICommand
{
    public Result Validate() => Result.Success;
}

public sealed record ProbeQuery : IRequest<ProbeQuery, ValueTask<Result<string>>>;

public sealed class ProbeCommandHandler(List<string> steps)
    : IRequestHandler<ProbeCommand, ValueTask<Result<string>>>
{
    public async ValueTask<Result<string>> Handle(ProbeCommand request, CancellationToken cancellationToken)
    {
        await Task.Yield();
        steps.Add("handler");
        return request.Fail ? throw new ProbeException() : "ok";
    }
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
