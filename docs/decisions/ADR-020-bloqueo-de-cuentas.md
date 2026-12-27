# ADR-020: Las cuentas se bloquean en orden y la espera tiene límite

## Contexto
`ACC-USD-2` tiene USD 500 y llegan dos pagos de 500 a la vez. Sin bloqueo, los dos leen 500, pasan la regla del saldo y escriben 0: salieron USD 1000 de una cuenta que tenía 500. La base no lo nota, porque 0 es un saldo válido, y el ledger cierra igual. El error solo se ve al comparar el saldo inicial más los asientos con el saldo final.

Bloquear trae otro problema. Si A→B toma A y pide B mientras B→A toma B y pide A, se esperan en círculo.

## Decisión
**Las dos cuentas se bloquean con una sola consulta, siempre en orden por id:**

```sql
SELECT * FROM accounts WHERE id = ANY(@ids) AND kind = 'Customer' ORDER BY id FOR UPDATE
```

- A→B y B→A piden primero la misma fila: el segundo espera sin tener nada tomado.
- Las cuentas no se leen antes del bloqueo. EF Core devolvería la copia vieja que ya tiene en memoria.
- Las cuentas puente quedan afuera en el mismo SQL: no se bloquean y siguen respondiendo 404.
- El handler revisa primero el origen y después el destino, así que el orden de los errores no cambia ([ADR-013](ADR-013-reglas-en-el-dominio-y-orden-de-validacion.md)).

**Qué pasa cuando la base no puede completar la transacción:**

| Qué pasó | Qué hace la API |
|---|---|
| Se esperó más de 3 s por un bloqueo (`55P03`) | 409 `CONCURRENCY_CONFLICT`, sin reintentar: ese pedido ya esperó |
| Deadlock (`40P01`) o conflicto de serialización (`40001`) | Hasta 3 reintentos, cada uno en una transacción nueva; si sigue, el mismo 409 |
| Cualquier otro error | 500 |

- Los tres errores se reconocen en un solo lugar, `PostgresConflict`, y pueden aparecer al bloquear, al guardar o en el `COMMIT`. Reintentar es seguro porque la base ya deshizo todo.
- Los reintentos los hace `ConcurrencyRetryBehavior`, por fuera de la transacción y del reintento por duplicado ([ADR-009](ADR-009-pipeline-transaccional.md)). No hay pausa entre ellos: cada intento empieza por ponerse en la fila de las cuentas.
- Cada reintento es un Warning (1013). Con el orden por id, un deadlock indica que otro proceso bloquea las cuentas de otra forma. El 409 final también es Warning (1014), y el contador lo suma como `rejected` con `code=CONCURRENCY_CONFLICT`.

**Los dos 409 piden lo contrario.** `CONCURRENCY_CONFLICT` se reintenta con el mismo `operationId`; `IDEMPOTENCY_KEY_REUSED` no se reintenta ([ADR-019](ADR-019-idempotencia.md)). El mensaje dice que *este intento* no movió dinero, y no que la operación no exista: otra copia del mismo pedido pudo retener las cuentas y terminar bien. Con el mismo id, el reintento devuelve esa transferencia.

**El límite de 3 s vale solo para los comandos.** Se fija al abrir la transacción (`set_config` local) y termina con ella. En la connection string regiría también para las migraciones, y una instancia que espera a que otra migre no arrancaría.

**Cada instancia abre hasta 20 conexiones.** Npgsql abre hasta 100 y PostgreSQL admite 100 en total: una ráfaga terminaba en 500 por `too many clients`. Con el tope, los pedidos que sobran esperan en la API. Bootstrap lo aplica siempre, sin depender de la connection string.

Los dos valores están en `appsettings.json` (`Database:MaxPoolSize` y `Database:LockTimeout`).

### Las migraciones, de a una instancia
Al probar dos instancias arrancando juntas sobre una base vacía, una se caía con `relation already exists`. EF Core bloquea cada migración por separado, pero lee una sola vez cuáles faltan: con varias pendientes, las dos aplicaban la misma. `TreasuryInitializer` toma ahora un bloqueo (`pg_advisory_lock`) que cubre todas. La segunda instancia espera sin límite y encuentra la base al día.

## Alternativas
- **Un bloqueo global en la API:** simple, pero frena transferencias entre cuentas que no tienen nada que ver y no sirve con dos instancias.
- **Control optimista, con `version` como token:** no bloquea, pero en una cuenta muy usada casi todos chocan y reintentan, y cada reintento vuelve a chocar. Sumarlo al bloqueo sería redundante: no hay otra forma de leer una cuenta para modificarla.
- **`SERIALIZABLE`:** la base detecta los choques sola, con el mismo problema de reintentos.
- **`UPDATE … SET balance = balance - 10 WHERE balance >= 10`:** atómico y rápido, pero la regla del saldo pasaría al SQL y saldría del dominio.
- **`SKIP LOCKED` o `NOWAIT`:** rechazar apenas la cuenta está ocupada convertiría una ráfaga normal en errores.
- **Subir `max_connections`:** corre el límite sin acelerar nada. Las transferencias de una misma cuenta van de a una: 200 simultáneas tardaron lo mismo, cerca de 2 s, con 10, 50 y 100 conexiones.
- **`503` para la espera agotada:** también es correcto, pero ahí la API funciona: lo ocupado son esas dos cuentas.

## Ganancia
Ninguna transferencia pisa a otra ni gasta un saldo ajeno, y el cliente siempre sabe si puede reintentar.

## Costo
- Las transferencias de una misma cuenta van de a una. En las pruebas, cada una ocupó la fila unos 5 ms.
- Una consulta más por transferencia, para fijar el límite. Va antes del bloqueo, así que no alarga la fila.
- Los 3 s valen para cada espera, no para el pedido entero. PostgreSQL espera una fila bloqueada en dos pasos: primero el turno de la fila y después a la transacción que la tiene, y `lock_timeout` cuenta de nuevo en cada paso. Quien es segundo en la fila puede esperar dos veces por la misma cuenta: medido con un límite de 1 s tardó 1,9 s, y con el de 3 s, 5,98 s.
- **Una cuenta trabada puede demorar a las demás.** Si algo la retiene, los pedidos que la esperan pueden ocupar las 20 conexiones, y las otras transferencias esperan un lugar.
- `/health` no compite por ese lugar: abre una conexión propia, fuera del pool, y la cierra. Si usara el pool, una cuenta trabada haría figurar caída a una base que está bien. Se comprobó con 120 pedidos contra una cuenta retenida: respondió 200 en 10 ms.
- A cambio, cada consulta a `/health` abre una conexión real, que no cuenta en el tope de 20. Con 300 consultas simultáneas a una API recién arrancada se alcanzó el límite de PostgreSQL y 5 respondieron 503; las 40 transferencias que corrían a la vez se aplicaron todas. Un orquestador pregunta cada varios segundos, no de a cientos.
- Si no se libera ninguna conexión en 15 s, la respuesta es 500, igual que con la base caída.
- **Sigue abierto un caso del ADR-019,** con el mismo id para dos pedidos entre cuentas distintas. No comparten ninguna fila, así que no se esperan.

## Mitigación
- Los tests de ráfaga, cruce y sobregiro comparan, cuenta por cuenta, el saldo inicial más los asientos con el saldo final.
- Se comprobó que fallan sin `FOR UPDATE`, sin el orden por id y con un pool de 100.
- Otros provocan un deadlock con otro proceso, una espera agotada y un conflicto en el `COMMIT`.
- Un test ocupa las 20 conexiones y comprueba que `/health/ready` sigue respondiendo 200.
- El [script de carga](../../scripts/load-concurrency.sh) lo mide contra la API en Docker: con 200 débitos sobre una cuenta que alcanza para 50 pasan 50. En una copia sin `FOR UPDATE` pasaron las 200: salieron USD 2000 de una cuenta que tenía 500. En otra que bloquea el origen y después el destino, en el orden del pedido, las cruzadas dieron 11 × `201` y 89 × `409`.
- El script no siempre detecta que falte solo el `ORDER BY id`: sin él, PostgreSQL recorre esta tabla en el orden físico de las filas, que casi siempre es el mismo para los dos sentidos. En tres corridas falló una. Los tests de concurrencia fallaron en las tres.
- Un test arranca tres instancias juntas sobre una base vacía, y otro retiene el bloqueo de las migraciones más tiempo que el límite.

## Cuándo cambiaría
- Con más de 4 instancias, 20 conexiones cada una no entran en las 100 de PostgreSQL: se bajaría el tope o se sumaría PgBouncer.
- Si una sola cuenta concentrara casi todo el tráfico, se la podría dividir en subcuentas o encolar sus movimientos.
