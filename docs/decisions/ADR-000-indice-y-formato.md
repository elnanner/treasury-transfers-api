# ADR-000: Índice y formato de los ADR

Un ADR (Architecture Decision Record) deja por escrito **qué** se decidió, **por qué** y **a qué costo**, para poder defenderlo meses después (o en una entrevista). Formato fijo: Contexto, Decisión, Alternativas, Ganancia, Costo, Mitigación, Cuándo cambiaría.

El índice crece con cada decisión: cada ADR se agrega a esta tabla en el mismo commit que lo introduce.

| ADR | Tema |
|---|---|
| [ADR-001](ADR-001-postgresql-con-ef-core.md) | PostgreSQL con EF Core en vez de un repositorio en memoria |
| [ADR-002](ADR-002-capas-y-bootstrap.md) | Capas y Bootstrap como único composition root |
| [ADR-003](ADR-003-ciclos-de-vida-di.md) | Ciclos de vida en la inyección de dependencias |
| [ADR-004](ADR-004-mediador-dispatchr.md) | Mediador DispatchR con behaviors |
| [ADR-005](ADR-005-observabilidad.md) | Observabilidad con ILogger y OpenTelemetry |
| [ADR-006](ADR-006-tests-de-arquitectura.md) | Tests de arquitectura |
| [ADR-007](ADR-007-dinero-decimal-y-numeric.md) | Dinero en `decimal` y `numeric` |
| [ADR-008](ADR-008-result-en-vez-de-excepciones.md) | `Result<T>` para los errores de negocio |
| [ADR-009](ADR-009-pipeline-transaccional.md) | La transacción vive en el pipeline |
| [ADR-010](ADR-010-controllers.md) | Controllers en vez de Minimal APIs |
| [ADR-011](ADR-011-ledger-inmutable.md) | Ledger inmutable |
| [ADR-012](ADR-012-partida-doble-y-cuentas-puente.md) | Ledger de partida doble y cuentas puente |
| [ADR-013](ADR-013-reglas-en-el-dominio-y-orden-de-validacion.md) | Reglas en el dominio y orden de validación |
| [ADR-014](ADR-014-reglas-del-tipo-de-cambio.md) | Cuándo se pide el `fx` y cómo se expresa |
| [ADR-015](ADR-015-truncar-al-convertir.md) | El monto convertido se trunca y tiene tope |
| [ADR-016](ADR-016-rechazar-la-entrada-invalida.md) | La entrada inválida se rechaza antes de tocar la base |
| [ADR-017](ADR-017-saldo-suficiente.md) | El saldo se revisa al final y la base no admite negativos |
| [ADR-018](ADR-018-contrato-de-errores.md) | Un solo cuerpo de error y el `code` como contrato |
| [ADR-019](ADR-019-idempotencia.md) | Idempotencia con huella e índice único |
| [ADR-020](ADR-020-bloqueo-de-cuentas.md) | Las cuentas se bloquean en orden y la espera tiene límite |
