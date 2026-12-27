# HU-E3: Inbox idempotente (extensión, fuera del alcance del enunciado)

**Como** equipo de contabilidad **quiero** que el consumidor procese cada evento una sola vez aunque llegue duplicado **para** no contabilizar dos veces la misma transferencia.

## Contexto
Como el dispatcher garantiza "al menos una vez", el broker puede entregar el mismo `TransferCompletedEvent` dos veces. Sin dedupe, el total contable de la transferencia se duplica.

## Reglas
- `AccountingConsumer` lee del broker y llama `IInboxRepository.TryRegister(messageId)`; si devuelve `false`, descarta el mensaje.
- El registro es una fila en `inbox_messages` con `message_id` único (insertar y capturar la violación `23505`).
- La proyección (`IAccountingProjection`, read model de ejemplo) mantiene conteo y total por transacción.
- El `messageId` es el `EventId` del evento (estable entre reintentos).

## Criterios de aceptación
- **Dado** un mensaje entregado una vez, **entonces** la proyección cuenta 1 y suma el monto una vez.
- **Dado** el mismo mensaje entregado 3 veces, **entonces** la proyección sigue en 1.
- **Dado** dos mensajes distintos, **entonces** cuenta 2.
- **Dado** `TryRegister` concurrente del mismo id, **entonces** exactamente uno obtiene `true`.

## Errores esperados
Ninguno hacia el cliente.

## Tests que la cubren
- Messaging/Integración (PostgreSQL real): consumidor (duplicados, concurrencia) y flujo completo outbox -> broker -> consumidor.
