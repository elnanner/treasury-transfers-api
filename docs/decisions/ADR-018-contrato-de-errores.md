# ADR-018: Un solo cuerpo de error y el `code` como contrato

## Contexto
Quien integra la API tiene que decidir solo qué hacer ante un rechazo: fondear la cuenta, avisar a compliance, corregir el pedido o reintentar. ASP.NET Core responde algunos errores con `ProblemDetails` (400 de un JSON ilegible, 415) y otros sin cuerpo (404 de una ruta, 405), y un pedido demasiado grande salía como `500`.

## Decisión
- **Todo error responde `{ code, message, traceId }`.** El `code` es estable y es lo que se programa; el `message` es para personas y puede cambiar; el `traceId` es el de los logs.
- **El HTTP agrupa la causa:** `400` el pedido está mal armado, `404` no existe, `409` choca con uno anterior, `422` el pedido está bien pero el estado de las cuentas lo impide (saldo, congelamiento, moneda), `500` falla nuestra. Saldo insuficiente es `422` y no `400`: el mismo pedido puede aceptarse después de fondear la cuenta.
- **`INVALID_REQUEST` es solo para un cuerpo que no se puede leer:** vacío, JSON mal formado, un tipo inválido o un número fuera de rango. Un campo ausente o en `null` conserva su código (`INVALID_AMOUNT`, `INVALID_CURRENCY`, etc.).
- **Los errores del protocolo HTTP conservan su status,** con códigos propios: `ROUTE_NOT_FOUND` (404), `METHOD_NOT_ALLOWED` (405, con el header `Allow`), `PAYLOAD_TOO_LARGE` (413) y `UNSUPPORTED_MEDIA_TYPE` (415). Se arman con `InvalidModelStateResponseFactory`, `UseStatusCodePages` y el `IExceptionHandler`, sin middleware propio, y se registran como Information (evento 1012).
- **`/health` queda fuera del contrato:** lo leen orquestadores y ya trae su cuerpo (`Healthy` o `Unhealthy`).
- **Un monto puede llegar como número o como texto** (`100` o `"100.00"`). Es el comportamiento web de ASP.NET Core y se mantiene: muchos clientes mandan el dinero como texto para no pasarlo por un número de punto flotante, como los de JavaScript. El texto se lee a `decimal` sin depender de la cultura y pasa por las mismas validaciones (`"10.005"` en USD es `INVALID_AMOUNT`); `"1.000,50"` no se adivina y es `INVALID_REQUEST`. Las respuestas siempre usan números.

- **El documento OpenAPI declara los montos y el `fx` con formato `decimal`** y el `traceId` como no nulo: con el `double` que pone .NET, un cliente generado desde el documento guardaría la plata en punto flotante binario, y el `traceId` viene en todas las respuestas de error.

## Alternativas
- **`ProblemDetails` (RFC 9457):** es el estándar, pero el contrato del ejercicio usa `code` y habría que agregarlo como extensión, con `type` y `title` que nadie leería.
- **Que el integrador lea el `message`:** un cambio de redacción o una traducción rompe su lógica sin que nada falle a la vista.
- **Dejar 404, 405 y 415 como vienen:** un cliente que se equivoca de URL o de header recibiría un cuerpo que su código no espera.
- **Rechazar el monto como texto:** rompería a clientes que hoy funcionan, sin evitar ningún error de dinero.

## Ganancia
Un solo formato para programar, y ningún error del cliente aparece como falla nuestra en los logs ni en las alertas.

## Costo
Los códigos son un compromiso: cambiar o quitar uno rompe a los clientes. `INVALID_REQUEST` no dice qué campo falló. Los campos del pedido admiten `null` en C#, así que la obligatoriedad se declara a mano en el documento OpenAPI.

**Límite conocido:** cuando el servidor rechaza un pedido al leerlo (`BadHttpRequestException`), se conserva su status, pero solo el 413 tiene código propio; cualquier otro, por ejemplo un `408` porque el cuerpo llega demasiado lento, sale con `INVALID_REQUEST`.

## Mitigación
Los tests comparan el `code` y el status de cada caso, y el documento OpenAPI lista los códigos de cada respuesta.

## Cuándo cambiaría
Si los clientes exigieran `ProblemDetails`, `code` y `traceId` entrarían como extensiones. Si hubiera que señalar el campo ilegible, se agregaría un detalle opcional sin tocar `code`.
