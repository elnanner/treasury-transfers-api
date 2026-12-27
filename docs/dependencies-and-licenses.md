# Dependencias y licencias

Antes de agregar un paquete se revisa su licencia y se anota acá. Nada comercial entra sin una decisión explícita. Las versiones están fijadas en [Directory.Packages.props](../Directory.Packages.props). Última revisión: 27-dic-2026, contra el paquete publicado en NuGet o el repositorio cuando se indica.

## En la aplicación

| Paquete | Versión | Licencia | Para qué |
|---|---|---|---|
| DispatchR.Mediator, DispatchR.Mediator.Abstractions | 2.3.1 | MIT (según el repositorio: el paquete no la declara) | Mediador ([ADR-004](decisions/ADR-004-mediador-dispatchr.md)) |
| Microsoft.EntityFrameworkCore.Relational, .Design | 10.0.16 | MIT | ORM y migraciones |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | PostgreSQL (permisiva) | EF Core sobre PostgreSQL |
| Npgsql.OpenTelemetry | 10.0.4 | PostgreSQL (permisiva) | Trazas de la base |
| Microsoft.Extensions.Logging.Abstractions | 10.0.16 | MIT | `ILogger` |
| Microsoft.AspNetCore.OpenApi | 10.0.16 | MIT | Documento OpenAPI |
| Scalar.AspNetCore | 3.6.0 | MIT | Interfaz del documento, solo en Development |
| OpenTelemetry.Extensions.Hosting, .Exporter.OpenTelemetryProtocol, .Instrumentation.AspNetCore, .Instrumentation.Http | 1.22.0 | Apache-2.0 | Trazas, métricas y logs |

## Solo en tests

| Paquete | Versión | Licencia |
|---|---|---|
| xunit | 2.9.3 | Apache-2.0 |
| CsCheck | 5.0.2 | Apache-2.0 |
| xunit.runner.visualstudio | 4.0.2 | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 18.13.0 | MIT |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.16 | MIT |
| Testcontainers.PostgreSql | 4.17.0 | MIT |
| Npgsql | 10.0.4 | PostgreSQL (permisiva) |
| NetArchTest.Rules | 1.3.2 | MIT (según el repositorio: el paquete no la declara) |
| coverlet.collector | 10.1.1 | MIT |

## Imágenes y herramientas

| Imagen | Nota |
|---|---|
| `postgres:17-alpine` | PostgreSQL, licencia propia permisiva |
| `mcr.microsoft.com/dotnet/sdk:10.0`, `mcr.microsoft.com/dotnet/aspnet:10.0` | .NET, MIT |
| `mcr.microsoft.com/aspire/dashboard:17` | Aspire, MIT. Visor opcional |
| `testcontainers/ryuk` | MIT. La descarga Testcontainers para limpiar después de los tests de integración |
| `actions/checkout`, `actions/setup-dotnet`, `actions/upload-artifact` | MIT. Solo en CI |

Docker Desktop requiere una suscripción paga en organizaciones grandes. El proyecto usa solo Docker Engine y Compose.

## Descartadas por licencia

- **MediatR 13 y posteriores:** licencia comercial. La última versión libre es la 12.5.0 (Apache-2.0). Ver [ADR-004](decisions/ADR-004-mediador-dispatchr.md).
