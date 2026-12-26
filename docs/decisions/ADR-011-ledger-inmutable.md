# ADR-011: Ledger inmutable

## Contexto
Una auditoría pregunta por qué una cuenta tiene ese saldo. Si los registros se pueden editar, la respuesta no es confiable.

## Decisión
Una `LedgerTransaction` se crea completa y no cambia. No tiene métodos que la modifiquen, y `ILedgerRepository` solo permite agregar. Un error se corrige con otra transacción en sentido contrario.

- Se registran solo las transferencias completadas. Un rechazo queda en los logs, no en el ledger.
- Guarda la moneda de origen y la de destino además de los montos, para poder conciliar sin consultar las cuentas.
- El estado es un `enum` guardado como texto (`Completed`): se entiende al leer la tabla y no depende del orden del `enum`.
- La fecha sale de `TimeProvider`, así los tests usan un reloj fijo.

El saldo también se guarda en la cuenta: leerlo no obliga a sumar toda la historia.

## Alternativas
- **Solo el saldo actual:** no explica cómo se llegó a él.
- **Transacciones editables con estados:** útiles para operaciones pendientes, que hoy no existen.
- **Event sourcing:** el saldo se calcularía siempre desde los eventos, a cambio de más complejidad en cada lectura.

## Ganancia
Cada saldo se puede explicar con sus movimientos.

## Costo
- La tabla solo crece.
- El saldo existe en dos lugares: la cuenta y la suma de sus asientos.
- La inmutabilidad la garantiza el código, no la base: el usuario de la API es dueño de las tablas y podría modificarlas con SQL.

## Mitigación
El saldo y los asientos se guardan en la misma transacción ([ADR-009](ADR-009-pipeline-transaccional.md)). Las claves foráneas impiden borrar una cuenta con movimientos.

## Cuándo cambiaría
- En producción, la API usaría un rol sin permiso de `UPDATE` ni `DELETE` sobre el ledger, distinto del que aplica las migraciones.
- Con mucho volumen, la tabla se dividiría por fecha.
