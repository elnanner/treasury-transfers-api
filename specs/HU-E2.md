# HU-E2: Dispatcher con retry, circuit breaker y dead-letter (extensión, fuera del alcance del enunciado)

**Como** equipo de plataforma **quiero** que los mensajes del outbox se publiquen de forma resiliente **para** tolerar un broker lento o caído sin afectar al `POST /transfers`.

## Contexto
El broker se cae a las 14:00. Las transferencias siguen funcionando (el outbox acumula) y al volver el broker se vacía solo. Mientras tanto no se martilla al broker caído.

## Reglas
- `OutboxDispatcher` (BackgroundService Singleton que crea un scope por lote) lee pendientes y publica vía `IMessagePublisher`.
- Pipeline de resiliencia (`Microsoft.Extensions.Resilience`, motor Polly): timeout por intento + retry exponencial con jitter + circuit breaker.
- Éxito: marcar procesado. Falla: incrementa `Attempts`; superado el máximo, `DeadLettered = true` con `LastError`.
- Garantía: **al menos una vez** (puede duplicar; el consumidor dedupe, HU-E3).
- `Messaging:Enabled=false` desactiva el dispatcher; las transferencias siguen funcionando.
- Los reintentos viven en el despacho asincrónico, no en el `POST` (idempotencia cubre al cliente).
- Se registran logs y métricas de entregas, reintentos y dead-letter.

## Criterios de aceptación
- **Dado** un publisher que falla 2 veces y luego anda, **entonces** el mensaje se publica y queda procesado.
- **Dado** un publisher que siempre falla, **entonces** tras N intentos el mensaje queda en dead-letter con el último error.
- **Dado** fallas consecutivas sobre el umbral, **entonces** el breaker abre y se dejan de llamar al publisher durante la ventana.
- **Dado** `Messaging:Enabled=false`, **entonces** no se despacha nada y el `POST` sigue en 201.

## Errores esperados
Ninguno hacia el cliente (proceso en segundo plano). Los errores se registran en `LastError` y en logs.

## Tests que la cubren
- Messaging: dispatcher con publisher fake (éxito, falla transitoria, dead-letter, breaker abierto).
- Integración: la API funciona con la mensajería deshabilitada.
