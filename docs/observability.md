# Observabilidad

Qué registra la API y cómo enviarlo a un destino externo. La decisión está en [ADR-005](decisions/ADR-005-observabilidad.md).

## Qué se emite

| Señal | Contenido |
|---|---|
| Logs | JSON por consola en el contenedor; texto simple al correr desde el IDE. Todos llevan el `TraceId`, y los de una transferencia, el `operationId`. |
| Trazas | Pedidos HTTP (menos los de `/health`), consultas a PostgreSQL y un span por caso de uso, con `treasury.operation_id` y `treasury.outcome`. |
| Métricas | `treasury.transfers`, con `outcome` (`completed`, `replayed`, `rejected`) y, en los rechazos, `code`. Además, las de ASP.NET Core, HttpClient y Npgsql. |

No se registran montos, cuerpos de pedidos ni credenciales. Un rechazo de negocio, como saldo insuficiente, no es un error.

## Eventos

| EventId | Nivel | Qué pasó |
|---|---|---|
| 1000 | Information | Se resolvió una consulta |
| 1001 | Information | Empezó una transferencia |
| 1002 | Information | Transferencia completada |
| 1003 | Information | Transferencia rechazada, con su `code` |
| 1004 | Information | Reintento de una transferencia ya registrada |
| 1005 | Warning | El `operationId` ya se había usado para otro pedido |
| 1006 | Information | Otra copia del mismo pedido lo registró primero |
| 1007 | Error | Excepción no controlada |
| 1008 | Critical | No se pudo preparar la base: la API no arranca |
| 1009 | Warning | La base todavía no responde al arrancar; se reintenta |
| 1010 | Warning | La base dejó de responder |
| 1011 | Information | La base volvió |
| 1012 | Information | Pedido rechazado antes de llegar a un caso de uso (ruta, método, formato o tamaño) |
| 1013 | Warning | Reintento por un deadlock o conflicto de serialización |
| 1014 | Warning | Transferencia abandonada por concurrencia (`409`) |

## Investigar una transferencia

Buscá por su `operationId`: aparece en los logs y como `treasury.operation_id` en la traza. Si partís de un error, el `traceId` del cuerpo de la respuesta lleva a los mismos registros.

## Visor local

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml up --build
```

Abre un visor en <http://localhost:18888>, sin login y accesible solo desde la máquina.

## Dynatrace u otro destino OTLP

La API exporta por OTLP solo si existe `OTEL_EXPORTER_OTLP_ENDPOINT`. Todo se configura con las variables estándar de OpenTelemetry, sin cambiar código.

**Esta configuración no se probó con una cuenta de Dynatrace.** Sale de su [documentación de la API OTLP](https://docs.dynatrace.com/docs/ingest-from/opentelemetry/otlp-api), consultada en diciembre de 2026.

Con Docker Compose, en un archivo `.env` en la raíz (no se versiona):

```
OTEL_EXPORTER_OTLP_ENDPOINT=https://<environment-id>.live.dynatrace.com/api/v2/otlp
OTEL_EXPORTER_OTLP_PROTOCOL=http/protobuf
OTEL_EXPORTER_OTLP_HEADERS=Authorization=Bearer <token>
OTEL_EXPORTER_OTLP_METRICS_TEMPORALITY_PREFERENCE=delta
```

- El endpoint no lleva `.apps`, aunque la dirección del navegador lo tenga.
- Dynatrace no admite gRPC ni JSON en esta API: usá `http/protobuf`.
- El token de plataforma necesita los permisos `openpipeline:logs:ingest`, `openpipeline:metrics:ingest` y `openpipeline:traces:ingest`.
- Las métricas tienen que ser `delta`: Dynatrace descarta los contadores acumulativos, que son el valor por defecto.

Al correr desde el IDE, definí esas mismas variables en el entorno del proceso. El token nunca va en un archivo versionado.
