# ADR-019: Idempotencia con huella e índice único

## Contexto
Un cliente transfiere USD 100, la red se corta antes de ver la respuesta y no sabe si la plata se movió. Tiene que poder reenviar el pedido sin moverla dos veces.

## Decisión
**La clave es el `operationId` y la huella confirma que es el mismo pedido.** La huella es el SHA-256 de `origen|destino|monto|moneda|fx`, sin ceros finales y sin depender del idioma de la máquina: `100` y `100.00` dan igual. Se guarda con la transacción.

| Situación | Respuesta |
|---|---|
| Id nuevo | 201 |
| Id registrado, misma huella | 200, `Idempotent-Replayed: true` y la transferencia original |
| Id registrado, otra huella | Provisorio: 500 sin mover dinero. La [HU-08](../../specs/HU-08.md) lo cambia por 409 |
| Id de un pedido que se rechazó | Se procesa como nuevo: un rechazo no guarda nada |

**La operación se busca antes que las cuentas y las reglas.** Un reintento informa algo que ya pasó, aunque hoy la cuenta esté congelada o vacía.

**Decide el índice único, no la búsqueda.** Dos copias simultáneas pueden buscar y no encontrar nada. La base deja guardar a una. La otra recibe un `23505`, se descarta entera y se repite una vez: ahora encuentra a la ganadora y responde 200.

**El `23505` se traduce solo si viene de `IX_ledger_transactions_operation_id`.** Se hace en un único lugar, `TreasuryDbContext.SaveChangesAsync`. Un choque de cualquier otro índice es un bug propio y responde 500.

### La segunda búsqueda, antes de rechazar
El índice solo protege a quien llega a guardar. `ACC-USD-2` tiene USD 500 y llegan dos copias de un pedido por 500:

1. B busca la operación y no la encuentra.
2. A confirma. La cuenta queda en 0.
3. B lee la cuenta, ve 0 y la rechazaría con `INSUFFICIENT_FUNDS`.

El cliente creería que no se movió nada, y sí se movió. Por eso, ante **cualquier** rechazo de una regla, el handler vuelve a buscar la operación antes de responder. Hay un solo punto donde lo hace, que cubre también una cuenta que se congeló o dejó de existir en el medio.

**El bloqueo de filas de la [HU-09](../../specs/HU-09.md) no la reemplaza: vuelve ese orden el habitual.** B busca, no encuentra nada y se queda esperando la fila que tiene A. Cuando A confirma y la suelta, B lee siempre el saldo ya descontado. El bloqueo evita que B lea un saldo viejo, pero B ya buscó, y no va a enterarse de que la operación existe si no vuelve a buscar.

Buscar una sola vez, después de bloquear, tampoco alcanza: cada reintento esperaría por las cuentas aunque no vaya a moverlas, y una cuenta que no existe no tiene fila que bloquear.

### Las filas anteriores
La migración calcula la huella real de cada fila, porque el ledger ya guarda todo lo que se pidió. Así también se reconoce el reintento de una operación vieja.

Si hay `operationId` repetidos, la migración falla, se deshace entera y la API no arranca. **No borra filas:** cada una es dinero que se movió.
- **En local:** `docker compose down -v`, que borra los datos.
- **En un ambiente real:** se concilia cada caso con el cliente. Si la segunda transferencia no correspondía, se compensa con otra en sentido contrario ([ADR-011](ADR-011-ledger-inmutable.md)). Después, una migración revisada tendría que dar un id propio a las filas repetidas.

## Alternativas
- **Solo el `operationId`, sin huella:** pedir USD 5000 con un id ya usado para USD 100 respondería que todo salió bien, con la transferencia de 100.
- **Comparar los campos guardados en vez de una huella:** hoy alcanzaría, porque el ledger los tiene todos. Con un campo nuevo que no se guarde, dejaría de alcanzar.
- **Solo buscar antes de insertar:** falla justo cuando dos copias llegan juntas.
- **Guardar las claves en memoria o en Redis:** se pueden perder o quedar distintas de lo que confirmó la base.
- **`REPEATABLE READ` en lugar de la segunda búsqueda:** B no vería el saldo nuevo, pero el choque sería otro error (`40001`) y condicionaría cómo se resuelve la concurrencia en la HU-09.
- **Un bloqueo por `operationId` (`pg_advisory_xact_lock`):** pondría en fila a las copias, pero agrega un mecanismo propio de PostgreSQL a cada transferencia para un caso poco frecuente.
- **`SaveChangesInterceptor` en vez de sobrescribir `SaveChangesAsync`:** hace lo mismo, pero hay que registrarlo aparte, y si se olvida el choque pasa a ser un 500.

## Ganancia
Ante la duda, el cliente reenvía el mismo pedido. También sirve después de un 500 o de un corte en pleno commit.

## Costo
- Una búsqueda por índice en cada transferencia y otra en cada rechazo.
- La fórmula de la huella está en C# y en la migración. Cambiarla obliga a migrar las huellas guardadas.
- Las claves no vencen: viven lo mismo que el ledger.
- **Queda un caso hasta la HU-09.** Si la cuenta se congela mientras A todavía no confirmó, B puede responder 422 y A terminar en 201. El dinero se mueve una sola vez, y al reenviar el pedido la respuesta es 200.

## Mitigación
- Los tests de las dos carreras fuerzan el orden de los pasos: frenan a un pedido en un comando elegido y dejan que el otro termine. Además hay una ráfaga de 20 copias.
- Un test compara la huella que calcula la migración con la de C#, y otro comprueba que los `operationId` repetidos frenan el arranque sin borrar nada.
- Otro hace chocar un índice distinto y comprueba que responde 500, sin reintento.

## Cuándo cambiaría
- Con varios clientes independientes, la clave sería cliente más `operationId`: hoy, el id de uno bloquea el de otro.
- Si la huella tuviera que cambiar, se guardaría con un número de versión.
