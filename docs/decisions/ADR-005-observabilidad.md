# ADR-005: Observabilidad con ILogger y OpenTelemetry

## Contexto
Cuando alguien pregunta qué pasó con una operación, hay que poder seguirla desde el pedido HTTP hasta la base, sin agregar logs de apuro ni exponer datos sensibles.

## Decisión
- **Logs:** `ILogger` con `[LoggerMessage]`, sin Serilog. JSON en el contenedor, texto en desarrollo.
- **Trazas y métricas:** OpenTelemetry para ASP.NET Core, `HttpClient` y Npgsql, más un span por caso de uso.
- **Exportación:** OTLP, configurada solo con las variables estándar `OTEL_*`. Sin `OTEL_EXPORTER_OTLP_ENDPOINT` no se exporta nada y la aplicación funciona igual.
- **Correlación:** `TraceId` en todos los logs, y el `operationId` de los comandos como scope del log y tag del span.
- **Se registra:** caso de uso, resultado y duración. De una transferencia, además, el inicio, las cuentas y la moneda. **No se registra:** montos, cuerpos, credenciales ni headers de autorización.
- **Contador `treasury.transfers`:** una medición por pedido, con `outcome` (`completed`, `replayed` o `rejected`) y, si se rechazó, su `code`. Se cuenta después del commit. Un pedido que termina en excepción no se cuenta ahí: figura en las métricas HTTP como 500.
- **Un rechazo de negocio es Information.** Error queda para lo que alguien tiene que arreglar. Un `operationId` reutilizado con otros datos es Warning (1005): no es una falla de la API, pero alguien tiene que mirar al cliente ([ADR-019](ADR-019-idempotencia.md)). También son Warning el reintento por un deadlock (1013) y el pedido que se rinde porque sus cuentas siguen ocupadas (1014): algo las está reteniendo ([ADR-020](ADR-020-bloqueo-de-cuentas.md)).
- **Cada falla se registra una vez,** donde se atiende: `GlobalExceptionHandler` en un pedido (1007) y `TreasuryInitializer` al arrancar (1008). EF Core también registra las suyas antes de lanzar la excepción; esos eventos pasan a Debug, incluido el de un `COMMIT` fallido. Así, crear una base vacía no muestra un Error por la tabla de migraciones que todavía no existe. Un pedido que se rechaza antes de llegar a un caso de uso (ruta, método, formato, tamaño o cuerpo ilegible) es Information (1012), no Error ([ADR-018](ADR-018-contrato-de-errores.md)).
- **La respuesta de error incluye el `traceId`,** nunca el detalle. Es igual en Development.
- `/health` no genera trazas: se llama cada pocos segundos y taparía las útiles.
- **El healthcheck de Docker usa readiness** (`/health`, que consulta la base con una conexión propia, fuera del pool: [ADR-020](ADR-020-bloqueo-de-cuentas.md)) y no `/health/live`: el estado del contenedor dice si la API puede atender pedidos, y Docker Compose no reinicia un contenedor por estar `unhealthy`. Se registra cuando la base deja de responder (1010, Warning) y cuando vuelve (1011), no cada consulta.

El destino de referencia es Dynatrace, que acepta OTLP solo con `http/protobuf` y métricas delta. El ejemplo está en [.env.example](../../.env.example). No se probó contra una cuenta real.

**El visor local de Aspire se activa con [docker-compose.observability.yml](../../docker-compose.observability.yml),** que agrega el visor y, en el mismo archivo, le indica a la API adónde exportar. Uno no queda activo sin el otro.

Se probó con Docker, sin archivo `.env`:
- **Con el visor:** recibió logs, trazas y métricas. Una consulta de cuenta dejó una sola traza con el pedido HTTP, `GetAccountQuery` y la consulta a PostgreSQL.
- **Sin el visor:** la API arrancó y respondió con el destino vacío. Un receptor puesto a propósito en su red, con el nombre del visor, no recibió nada en más de un minuto.

## Alternativas
- **Serilog:** más destinos y formatos, pero otra dependencia para algo que la plataforma ya resuelve.
- **Liveness en el healthcheck de Docker:** el contenedor seguiría `healthy` con la base caída y habría que consultar `/health` para enterarse.
- **Perfil de Docker Compose para el visor:** un comando más corto, pero `--profile` enciende el contenedor sin cambiar las variables de la API, y el visor abre sin datos.
- **Destino del visor fijo en la API:** sin el visor, exportaría a un host inexistente.
- **Agente o SDK de un proveedor:** menos configuración, a cambio de atar el código a ese proveedor.

## Ganancia
Cambiar de herramienta es cambiar variables de entorno.

## Costo
Varios paquetes de OpenTelemetry, variables que hay que conocer y un comando más largo para levantar el visor.

## Mitigación
El visor local permite ver el resultado sin cuenta, token ni configuración.

## Cuándo cambiaría
- En un orquestador que reinicia contenedores, como Kubernetes, `/health/live` iría en la prueba de liveness y `/health/ready` en la de readiness: reiniciar la API no arregla la base.
- Con mucho tráfico se agregaría muestreo de trazas y un OpenTelemetry Collector intermedio.
