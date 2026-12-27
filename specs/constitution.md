# Constitución del proyecto: Treasury Transfers API

Principios no negociables. Si una decisión de diseño los contradice, gana la constitución (o se escribe un ADR que la enmiende).

1. **Dinero = `decimal` + moneda, nunca `double`/`float`.** Con `double`, `0.1 + 0.2 != 0.3`; en tesorería eso es un descuadre contable. En la base: `numeric` (ADR-007).
2. **La escala la manda la moneda.** USD/ARS = 2 decimales, CLP = 0. Un monto con más decimales se rechaza (`INVALID_AMOUNT`), no se redondea en silencio. Lo guardado es lo aplicado: el `fx` admite hasta 6 decimales y se rechaza si trae más.
3. **El redondeo se trunca y es una política explícita.** El monto acreditado tras un fx se trunca hacia cero; si da 0 es `AMOUNT_TOO_SMALL`. Nunca acreditamos más que el valor exacto.
4. **Errores de negocio con `Result<T>`, no excepciones.** "Saldo insuficiente" es un resultado esperado, no una falla. Las excepciones quedan para bugs e infraestructura (ADR-008).
5. **Idempotencia obligatoria.** `operationId` + huella (sha256) del payload. Mismo id y misma huella = replay; mismo id y otra huella = 409. Una operación rechazada no consume la clave. El árbitro final es un índice único en la base (ADR-019).
6. **Atomicidad.** Débito, crédito y asientos del ledger se confirman juntos o no se confirma nada: la transacción la maneja un behavior del pipeline, no cada handler (ADR-009). El mensaje de outbox, en esa misma transacción, es una extensión, fuera del alcance del enunciado.
7. **Sin deadlocks.** Las cuentas se bloquean (`SELECT … FOR UPDATE`) siempre en orden determinístico por id (ADR-020).
8. **El ledger es inmutable y de partida doble.** Nunca se edita ni se borra una transacción; se corrige con una contraoperación. Los asientos de cada transacción suman cero **por moneda**; las cuentas puente de cambio no son operables (ADR-011, ADR-012).
9. **Reglas de negocio en el dominio, una sola vez.** `Account`, `Money` y `FundsTransfer` deciden; el handler solo coordina y la aplicación no repite reglas (ADR-013).
10. **Capas con dependencias hacia adentro y un solo composition root.** Domain no conoce a nadie; Application depende de Domain; Infrastructure implementa los puertos; **Infrastructure.Bootstrap** es el único que referencia Infrastructure y arma el DI; la API no puede usar tipos de Infrastructure (lo fuerza un test) (ADR-002, ADR-006).
11. **TDD y tests sin magia.** Primero el test que falla, después el código. xunit + `Assert` nativo, fakes escritos a mano (sin Moq ni FluentAssertions). Lo crítico (concurrencia, idempotencia, estado final de la plata) se prueba contra PostgreSQL real.
12. **Contrato de errores único:** `{ "code": "...", "message": "...", "traceId": "..." }` con código HTTP estable. Todo se traduce en un solo lugar.
13. **Resiliencia donde es seguro** (extensión, fuera del alcance del enunciado, salvo lo que cubre la idempotencia). Retry y circuit breaker en el despacho asincrónico; nunca reintentos ciegos sobre un `POST` sin idempotencia.
14. **Entrega al menos una vez + consumidor idempotente** (outbox + inbox), no promesas de exactly-once (extensión, fuera del alcance del enunciado).
15. **El alcance extra se justifica.** Todo lo que excede el enunciado (PostgreSQL, Bootstrap, mediador, observabilidad) tiene un ADR con su trade-off. Outbox e inbox son una extensión, fuera del alcance del enunciado.
16. **Se ejecuta con un comando.** `docker compose up --build` levanta base y API; README, `GET /health`; la solución levanta y los tests pasan en limpio.
17. **Persistencia real: PostgreSQL + EF Core.** Sin repositorio en memoria. Migraciones al arrancar; si fallan, la app no arranca. Sin `Update()` sobre entidades ya trackeadas (ADR-001).
18. **Observabilidad nativa.** `ILogger` con `LoggerMessage`, trazas y métricas con OpenTelemetry exportadas por OTLP y configuradas por variables de entorno; correlación por `TraceId` y `operationId`. Un rechazo de negocio no es un Error. Sin credenciales ni cuerpos en los logs (ADR-005).
19. **Dependencias con licencia verificada.** Cada paquete se revisa y se anota en `docs/dependencies-and-licenses.md`; nada comercial sin una decisión explícita.
20. **Sin secretos en el repo.** Credenciales por variables de entorno (`.env.example`), usuario de base propio, `user-secrets` en local.
21. **Código propio y comentarios en español que explican el porqué**, con nombres en inglés.
