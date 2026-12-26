using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Treasury.Api;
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

// "await using" vacía los logs pendientes aunque el arranque falle.
await using var app = builder.Build();

await app.Services.InitializeTreasuryAsync();

// live: el proceso responde. ready: además llega a la base.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health");
app.MapControllers();

await app.RunAsync();
return 0;
