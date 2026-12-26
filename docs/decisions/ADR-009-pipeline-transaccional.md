# ADR-009: La transacción vive en el pipeline

## Contexto
Una transferencia escribe dos saldos, una cabecera y dos asientos. Si el proceso se corta después del débito, sin una transacción desaparecen USD 100.

## Decisión
`TransactionBehavior` abre una transacción antes de cada comando y decide al final:

| Resultado | Qué hace |
|---|---|
| Exitoso | `SaveChanges` y `Commit` |
| Rechazo de negocio | Nada: se descarta la transacción |
| Excepción | Se descarta la transacción y la excepción sigue su camino |

El orden, de afuera hacia adentro:

1. **`LoggingBehavior`** registra el inicio y el resultado final, también si hubo un reintento.
2. **`ValidationBehavior`** rechaza un pedido mal formado sin abrir una transacción.
3. **`DuplicateOperationRetryBehavior`** repite el comando una vez si otro pedido registró primero la misma operación. Está fuera de la transacción porque PostgreSQL no permite seguir usando una que falló.
4. **`TransactionBehavior`** envuelve al handler.

El handler no abre la transacción ni llama a `SaveChanges`. Las consultas no abren transacción.

### Qué falta
- **Idempotencia ([HU-07](../../specs/HU-07.md)):** todavía no hay un índice único por `operation_id`, así que el reintento está conectado pero nada lo activa. Se prueba con una falla simulada.
- **Concurrencia ([HU-09](../../specs/HU-09.md)):** todavía no se bloquean las filas. Dos transferencias simultáneas pueden leer el mismo saldo y una pisa a la otra. `SELECT … FOR UPDATE` necesita una transacción abierta antes de leer, y este orden ya la garantiza.

## Alternativas
- **Transacción en cada handler:** explícita, pero un olvido deja dinero a medio mover.
- **Transacción en el controller:** la atomicidad dependería de HTTP, y otro punto de entrada no la tendría.
- **Solo `SaveChanges`:** ya es atómico para lo que escribe, pero no protege lo que se leyó antes, que es lo que necesita el bloqueo de filas.

## Ganancia
Un caso de uso nuevo es atómico sin hacer nada, y el handler se prueba sin base.

## Costo
- Leyendo el handler no se ve quién guarda.
- La conexión a la base queda ocupada mientras corre el handler: no debe llamar a servicios externos.

## Mitigación
- Tests con el registro real fijan el orden, el commit y el descarte.
- Un test de integración hace fallar el `COMMIT`, con todo ya enviado a la base, y comprueba que no quedó nada.

## Cuándo cambiaría
Si un caso de uso tuviera que llamar a un servicio externo, se dividiría en pasos con su propia transacción.
