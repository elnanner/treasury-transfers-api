# HU-O1: Observabilidad (logs, trazas y métricas)

**Como** equipo de operaciones **quiero** investigar cualquier transferencia con un `operationId` **para** saber dónde mirar cuando algo falla, y poder verlo en una herramienta como Dynatrace.

## Reglas
- Logs con `ILogger` y `[LoggerMessage]` (EventId fijos), sin Serilog; un rechazo de negocio es Information, no Error. No se loguean credenciales, cuerpos ni montos (ADR-005).
- `TraceId` en todos los logs; `operationId` como scope del logger y tag del span.
- Trazas (ASP.NET Core, HttpClient, Npgsql y un span por comando) y métricas (`treasury.transfers`, más las de ASP.NET Core, HttpClient y Npgsql) con OpenTelemetry. El gauge del outbox es una extensión, fuera del alcance del enunciado.
- Exportación OTLP **solo** por variables de entorno estándar (`http/protobuf`, temporalidad delta para Dynatrace); sin endpoint no se exporta nada y la app funciona igual. Sin tokens en el repo.
- Visor local opcional (dashboard de Aspire) con un solo comando y sin editar `.env`; sin el visor, la API no intenta exportarle (ADR-005).
- Domain no depende de logging; no se loguea lo mismo en el behavior y en el handler.

## Criterios de aceptación
- **Dado** una transferencia, **entonces** hay un log de inicio y uno de resultado con el mismo `operationId` y `TraceId`.
- **Dado** un rechazo por saldo, **entonces** se registra con su `code` en nivel Information.
- **Dado** una excepción inesperada, **entonces** un único log Error y 500 genérico.
- **Dado** `OTEL_EXPORTER_OTLP_ENDPOINT` ausente, **entonces** la app arranca y responde.

## Tests que la cubren
- Unitarios: behaviors con `ILogger` fake (eventos y niveles).
- Integración: el `traceId` del cuerpo de error coincide con el de la traza.
