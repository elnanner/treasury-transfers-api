using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Scalar.AspNetCore;
using Treasury.Api;
using Treasury.Api.Errors;
using Treasury.Api.OpenApi;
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
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    // Sin esto, MVC responde 415 con ProblemDetails; así sale vacío y lo completa UseStatusCodePages.
    options.SuppressMapClientErrors = true;
    // El cuerpo no se pudo leer (JSON mal formado, un tipo inválido o un número fuera de rango).
    options.InvalidModelStateResponseFactory = context =>
        new BadRequestObjectResult(RequestErrors.Refuse(context.HttpContext, StatusCodes.Status400BadRequest));
});
builder.Services.AddApiDocumentation();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// "await using" vacía los logs pendientes aunque el arranque falle.
await using var app = builder.Build();

await app.Services.InitializeTreasuryAsync();

// Va primero para cubrir todo lo que sigue. También en Development: el contrato de error es el mismo.
// La función vacía es necesaria: sin ella, ASP.NET Core exige configurar ProblemDetails.
app.UseExceptionHandler(_ => { });

// Solo actúa sobre errores sin cuerpo: ruta inexistente (404), método no permitido (405) y formato no admitido (415).
// No toca los errores de negocio ni el 503 de /health, que ya traen el suyo.
app.UseStatusCodePages(context => context.HttpContext.Response.WriteAsJsonAsync(
    RequestErrors.Refuse(context.HttpContext, context.HttpContext.Response.StatusCode),
    context.HttpContext.RequestAborted));

// live: el proceso responde. ready: además llega a la base.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health");
app.MapControllers();
app.MapOpenApi();
if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
}

await app.RunAsync();
return 0;
