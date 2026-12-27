# HU-E1: Outbox atómico (extensión, fuera del alcance del enunciado)

**Como** equipo de contabilidad **quiero** que cada transferencia completada genere un evento **sin perderlo ni inventarlo** **para** que sistemas downstream (contabilidad, reportes) se enteren.

## Contexto
Problema del dual write: si guardo la transferencia y después publico al broker, un crash entre ambos pasos deja plata movida sin aviso (o aviso sin plata). Solución: guardar el evento como fila en la misma transacción.

## Reglas
- El handler arma un `TransferCompletedEvent` y lo agrega a la tabla `outbox_messages` en el mismo contexto; se confirma en la **misma transacción** que saldos, ledger y asientos (la confirma el behavior de transacción).
- Rechazos y replays no generan mensajes.
- `OutboxMessage.Id` = `EventId` (sirve de clave de dedupe aguas abajo).

## Criterios de aceptación
- **Dado** una transferencia exitosa, **entonces** existe exactamente un mensaje pendiente con `Type = TransferCompletedEvent` y el payload JSON de la operación.
- **Dado** una transferencia rechazada, **entonces** el outbox no cambia.
- **Dado** un replay, **entonces** no se agrega otro mensaje.
- **Dado** un fallo antes de confirmar, **entonces** ni ledger ni outbox quedan escritos.

## Errores esperados
Ninguno nuevo hacia el cliente; el outbox es transparente para el `POST`.

## Tests que la cubren
- Unitarios: fábrica de mensajes y handler (eventos).
- Integración (PostgreSQL real): un evento por transferencia exitosa, ninguno en rechazo ni replay, atomicidad.
