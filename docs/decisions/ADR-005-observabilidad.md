# ADR-005: Observabilidad con ILogger y OpenTelemetry

## Contexto
Cuando alguien pregunta qué pasó con una operación, hay que poder seguirla desde el pedido HTTP hasta la base, sin agregar logs de apuro ni exponer datos sensibles.

## Decisión
- **Logs:** `ILogger` con `[LoggerMessage]`, sin Serilog. JSON en el contenedor, texto en desarrollo.
- **Trazas y métricas:** OpenTelemetry para ASP.NET Core, `HttpClient` y Npgsql, más un span por caso de uso.
- **Exportación:** OTLP, configurada solo con las variables estándar `OTEL_*`. Sin `OTEL_EXPORTER_OTLP_ENDPOINT` no se exporta nada y la aplicación funciona igual.
- **Correlación:** `TraceId` en todos los logs, y el `operationId` de los comandos como scope del log y tag del span.
- **Se registra:** caso de uso, resultado y duración. **No se registra:** montos, cuerpos, credenciales ni headers de autorización.
- **Un rechazo de negocio es Information.** Error queda para lo que alguien tiene que arreglar.
- `/health` no genera trazas: se llama cada pocos segundos y taparía las útiles.

El destino de referencia es Dynatrace, que acepta OTLP solo con `http/protobuf` y métricas delta. El ejemplo está en [.env.example](../../.env.example). No se probó contra una cuenta real; sí contra el visor local de Aspire.

## Alternativas
- **Serilog:** más destinos y formatos, pero otra dependencia para algo que la plataforma ya resuelve.
- **Agente o SDK de un proveedor:** menos configuración, a cambio de atar el código a ese proveedor.

## Ganancia
Cambiar de herramienta es cambiar variables de entorno.

## Costo
Varios paquetes de OpenTelemetry, y variables que hay que conocer.

## Mitigación
Un visor local opcional, en el perfil `observability` de Docker Compose, permite ver el resultado sin cuenta ni token.

## Cuándo cambiaría
Con mucho tráfico se agregaría muestreo de trazas y un OpenTelemetry Collector intermedio.
