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

1. **`LoggingBehavior`** registra el inicio y cuenta el resultado final. Como es el más externo, una transferencia figura como completada solo después del commit, y un pedido que se reintentó cuenta una vez.
2. **`ValidationBehavior`** rechaza un pedido mal formado sin abrir una transacción.
3. **`ConcurrencyRetryBehavior`** repite el comando si la base lo deshizo por un conflicto con otro, y responde 409 si no se resuelve ([ADR-020](ADR-020-bloqueo-de-cuentas.md)).
4. **`DuplicateOperationRetryBehavior`** repite el comando una vez si otro pedido registró primero la misma operación ([ADR-019](ADR-019-idempotencia.md)). Está fuera de la transacción para que el intento que chocó se descarte entero.
5. **`TransactionBehavior`** envuelve al handler.

El handler no abre la transacción ni llama a `SaveChanges`. Las consultas no abren transacción.

El bloqueo de las cuentas (`SELECT … FOR UPDATE`) depende de este orden: necesita una transacción abierta antes de leer, y dura hasta que termina.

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
