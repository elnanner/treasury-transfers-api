using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Treasury.Api;
using Treasury.Api.Errors;
using Treasury.Infrastructure.Bootstrap;

// El HEALTHCHECK de Docker ejecuta este mismo binario: la imagen de ASP.NET no trae curl ni wget.
if (args.Contains(HealthProbe.Argument))
{
    return await HealthProbe.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);

// También en producción: detecta al arrancar un Singleton que retenga un DbContext.
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});

builder.Services.AddTreasury(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// "await using" vacía los logs pendientes aunque el arranque falle.
await using var app = builder.Build();

await app.Services.InitializeTreasuryAsync();

// Va primero para cubrir todo lo que sigue. También en Development: el contrato de error es el mismo.
// La función vacía es necesaria: sin ella, ASP.NET Core exige configurar ProblemDetails.
app.UseExceptionHandler(_ => { });

// live: el proceso responde. ready: además llega a la base.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health");
app.MapControllers();

await app.RunAsync();
return 0;
