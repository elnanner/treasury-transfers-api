# Treasury Transfers API

API de tesorería para mover dinero entre cuentas internas, en la misma moneda o convirtiendo con un tipo de cambio. Cada transferencia se aplica entera o no se aplica, y reintentar un pedido no mueve el dinero dos veces. Está hecha con .NET 10 y PostgreSQL.

## Levantarlo

Hace falta Docker con Docker Compose y el puerto 8080 libre ([¿está ocupado?](#el-puerto-8080-está-ocupado)). No hace falta instalar .NET ni PostgreSQL.

```bash
docker compose up --build
```

La primera vez tarda más, porque descarga las imágenes. La base se crea sola, con las cuentas de ejemplo. Está lista cuando `curl http://localhost:8080/health` responde `Healthy`.

> En Windows PowerShell usá `curl.exe` en lugar de `curl`.

## Primera transferencia

Con la API levantada, en **otra terminal**, pasá USD 100.00 de `ACC-USD-1` a `ACC-USD-2`:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100.00,"currency":"USD"}'
```

En Windows PowerShell, que maneja las comillas de otra forma:

```powershell
Invoke-RestMethod -Method Post http://localhost:8080/transfers -ContentType application/json -Body '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100.00,"currency":"USD"}'
```

Responde `201`. El `id` y `createdAt` cambian en cada transferencia:

```json
{"id":"tx-01a2b340-98b6-799d-9254-b8bf69039c49","operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","status":"COMPLETED","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amountDebited":100.00,"amountCredited":100.00,"createdAt":"2026-12-26T16:48:04.790Z"}
```

La cuenta destino tenía 500.00 y ahora tiene 600.00:

```bash
curl http://localhost:8080/accounts/ACC-USD-2
```

```json
{"id":"ACC-USD-2","currency":"USD","balance":600.00,"status":"ACTIVE"}
```

## Contenido

- [Desde el IDE: F5 o dotnet run](#desde-el-ide-f5-o-dotnet-run)
- [Probar](#probar): cuentas, rechazos, reintentos, conversión y [errores](#errores)
- [El ledger: partida doble y cuentas puente](#el-ledger-partida-doble-y-cuentas-puente)
- [Tests](#tests) y [prueba de carga](#prueba-de-carga)
- [Ver logs y trazas](#ver-logs-y-trazas-opcional)
- [Apagar](#apagar) y [problemas comunes](#problemas-comunes)
- [Qué queda afuera](#qué-queda-afuera)
- [Decisiones](#decisiones) y [organización del código](#cómo-está-organizado)

Docker Desktop requiere una suscripción paga en organizaciones grandes. El proyecto usa solo Docker Engine y Compose, así que alternativas como Podman o Rancher Desktop deberían servir, pero no se probaron.

## Desde el IDE: F5 o dotnet run

Para depurar la API en esta máquina, con la base en Docker. Hace falta el SDK de .NET 10 (con Visual Studio 2026, o VS Code con C# Dev Kit) y Docker. Los comandos sirven en Git Bash y en PowerShell.

**1. Levantar la base.** El `docker-compose.yml` no publica PostgreSQL, para no chocar con uno que ya tengas. [docker-compose.dev.yml](docker-compose.dev.yml) lo publica en `127.0.0.1:5433`:

```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d --wait db
```

**2. Cargar la cadena de conexión**, una sola vez. `user-secrets` la guarda en tu perfil de usuario, fuera del repositorio, y la API la lee solo en Development:

```bash
dotnet user-secrets set "ConnectionStrings:Treasury" "Host=localhost;Port=5433;Database=treasury;Username=treasury_app;Password=local-app-only" --project src/Treasury.Api
```

La contraseña por defecto es solo para uso local. Si la cambiaste en `.env`, usá la tuya. Si el puerto 5433 está ocupado, poné `DB_PORT` en `.env` y el mismo número en `Port`. Sin la cadena, la API no arranca y lo dice.

**3. Arrancar** con F5 sobre el proyecto `Treasury.Api`, o con:

```bash
dotnet run --project src/Treasury.Api
```

La API queda en `http://localhost:5080`, y la interfaz para probarla (Scalar), en <http://localhost:5080/scalar/v1>. En los ejemplos de este README, cambiá el puerto 8080 por 5080.

Para terminar, `Ctrl+C` y `docker compose down`. Para borrar la cadena guardada: `dotnet user-secrets remove "ConnectionStrings:Treasury" --project src/Treasury.Api`.

## Probar

Los ejemplos usan `curl` y PowerShell contra Docker. Como alternativa, podés probar desde el navegador con **Scalar**, en <http://localhost:5080/scalar/v1>. Solo existe al correr la API [desde el IDE](#desde-el-ide-f5-o-dotnet-run), no con `docker compose up`.

### Consultar una cuenta

```bash
curl http://localhost:8080/accounts/ACC-ARS-1
```

```json
{"id":"ACC-ARS-1","currency":"ARS","balance":1000000.00,"status":"ACTIVE"}
```

Una cuenta que no existe responde `404`:

```bash
curl -i http://localhost:8080/accounts/NOPE
```

```json
{"code":"ACCOUNT_NOT_FOUND","message":"Account 'NOPE' does not exist.","traceId":"cc32c494c16415d28133de3b2c64d080"}
```

Todos los errores tienen esa forma ([catálogo](#errores)). El `traceId` cambia en cada pedido y sirve para encontrarlo en los logs.

Cuentas de ejemplo:

| Cuenta | Moneda | Saldo inicial | Estado |
|---|---|---|---|
| `ACC-USD-1` | USD | 10000.00 | `ACTIVE` |
| `ACC-USD-2` | USD | 500.00 | `ACTIVE` |
| `ACC-ARS-1` | ARS | 1000000.00 | `ACTIVE` |
| `ACC-CLP-1` | CLP | 0 | `ACTIVE` |
| `ACC-FROZEN` | USD | 9999.00 | `FROZEN` |

Una cuenta `FROZEN` (congelada, por ejemplo por compliance) se puede consultar, pero no puede enviar ni recibir dinero.

La tabla `accounts` tiene además tres cuentas de sistema, `FX-BRIDGE-USD`, `FX-BRIDGE-ARS` y `FX-BRIDGE-CLP`, que respaldan las conversiones. Para la API no existen.

### Rechazos

Si se rechaza, no se mueve dinero:

| Situación | HTTP | `code` |
|---|---|---|
| Falta `operationId`, es `null` o es `00000000-0000-0000-0000-000000000000` | 400 | `INVALID_OPERATION_ID` |
| Falta el id de una cuenta | 400 | `INVALID_ACCOUNT_ID` |
| El origen y el destino son la misma cuenta | 400 | `SAME_ACCOUNT` |
| `currency` no es `USD`, `ARS` ni `CLP`, en mayúsculas | 400 | `INVALID_CURRENCY` |
| `amount` cero, negativo, mayor que un billón o con más decimales que la moneda | 400 | `INVALID_AMOUNT` |
| Una de las cuentas no existe | 404 | `ACCOUNT_NOT_FOUND` |
| El origen o el destino está congelado | 422 | `ACCOUNT_FROZEN` |
| `currency` no es la moneda de la cuenta origen | 422 | `CURRENCY_MISMATCH` |
| La cuenta origen no tiene saldo suficiente | 422 | `INSUFFICIENT_FUNDS` |

Los decimales de más no se redondean: USD 10.005 se rechaza ([por qué](docs/decisions/ADR-016-rechazar-la-entrada-invalida.md)). USD y ARS admiten 2 decimales, y CLP ninguno.

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a17","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":10.005,"currency":"USD"}'
```

```json
{"code":"INVALID_AMOUNT","message":"amount must be greater than zero, at most 1000000000000, with at most 2 decimals for USD.","traceId":"04ccfdef321bd7f9046e5a690b18bdb5"}
```

Los pedidos mal formados (los `400` de la tabla) se rechazan sin consultar la base. Con varios campos mal se informa el primero.

Enviar dinero a la cuenta congelada:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a21","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-FROZEN","amount":100.00,"currency":"USD"}'
```

```json
{"code":"ACCOUNT_FROZEN","message":"Account 'ACC-FROZEN' is frozen.","traceId":"c38c5b2deedcea88d7fd38b366677509"}
```

Se puede transferir todo el saldo, pero no un centavo más. `ACC-USD-2` empieza con 500.00 y en el primer ejemplo recibió 100.00, así que tiene 600.00:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a25","sourceAccountId":"ACC-USD-2","targetAccountId":"ACC-USD-1","amount":600.01,"currency":"USD"}'
```

```json
{"code":"INSUFFICIENT_FUNDS","message":"Account 'ACC-USD-2' does not have enough funds.","traceId":"761cf7e94a4de06a9ab109fda6609ba8"}
```

Un rechazo no cambia saldos ni agrega asientos al ledger. El saldo se revisa al final: si además falta el `fx`, se informa primero el `fx`.

### Reintentar sin duplicar

Si no llegó la respuesta, reenviá el mismo pedido con el mismo `operationId`. Repetir la primera transferencia:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100,"currency":"USD"}'
```

Responde `200` en lugar de `201`, con el header `Idempotent-Replayed: true` y la transferencia original: mismo `id` y mismo `createdAt`. Los saldos no cambian.

```json
{"id":"tx-01a2b340-98b6-799d-9254-b8bf69039c49","operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","status":"COMPLETED","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amountDebited":100.00,"amountCredited":100.00,"createdAt":"2026-12-26T16:48:04.790Z"}
```

- `100` y `100.00` son el mismo pedido.
- El reintento responde igual aunque después la cuenta se haya congelado o quedado sin saldo.
- Un pedido rechazado no gasta su `operationId`: con fondos, el mismo pedido se procesa.
- Si dos copias llegan a la vez, una responde `201` y la otra `200` ([cómo](docs/decisions/ADR-019-idempotencia.md)).

Un `operationId` identifica un solo pedido. Si se reutiliza con otro origen, destino, monto, moneda o `fx`, responde `409` y no mueve dinero. Por ejemplo, el de la primera transferencia con otro monto:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":5000.00,"currency":"USD"}'
```

```json
{"code":"IDEMPOTENCY_KEY_REUSED","message":"operationId was already used for a different transfer.","traceId":"68dff5f40ecaf45edc9ba6242f87c0b7"}
```

El `409` se informa antes que cualquier rechazo de las cuentas: un pedido con un id ya usado y sin saldo responde `409`, no `INSUFFICIENT_FUNDS`. Los pedidos mal formados siguen siendo `400`. La API lo registra como advertencia, con la transacción que usó el id primero.

Diez copias simultáneas de un pedido que vacía `ACC-USD-2` (Git Bash, Linux o macOS):

```bash
for i in $(seq 1 10); do
  curl -s -o /dev/null -w '%{http_code}\n' -X POST http://localhost:8080/transfers \
    -H "Content-Type: application/json" \
    -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a30","sourceAccountId":"ACC-USD-2","targetAccountId":"ACC-USD-1","amount":600.00,"currency":"USD"}' &
done | sort | uniq -c
```

```
      9 200
      1 201
```

### Transferir entre monedas

`fx` son unidades de la moneda destino por 1 de la moneda origen. `amount` y `currency` van siempre en la moneda de la cuenta origen. Para pasar USD 100.00 a pesos argentinos a 1000:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a12","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amount":100.00,"currency":"USD","fx":1000}'
```

```powershell
Invoke-RestMethod -Method Post http://localhost:8080/transfers -ContentType application/json -Body '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a12","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amount":100.00,"currency":"USD","fx":1000}'
```

Responde `201`. Se debitan USD 100.00 y se acreditan ARS 100000.00:

```json
{"id":"tx-01a2b3bb-1a4a-76f5-811f-3e4946d6b348","operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a12","status":"COMPLETED","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amountDebited":100.00,"amountCredited":100000.00,"createdAt":"2026-12-26T19:01:53.354Z"}
```

El monto convertido se **trunca** a los decimales de la moneda destino, y el peso chileno no tiene. USD 1.00 a 950.7 acredita CLP 950:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a13","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-CLP-1","amount":1.00,"currency":"USD","fx":950.7}'
```

```json
{"id":"tx-01a2b3bb-1a96-7aa7-8a5a-8def5b8fea75","operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a13","status":"COMPLETED","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-CLP-1","amountDebited":1.00,"amountCredited":950,"createdAt":"2026-12-26T19:01:53.430Z"}
```

El `fx` aplicado queda guardado en el ledger. Errores propios de la conversión, que tampoco mueven dinero:

| Situación | HTTP | `code` |
|---|---|---|
| Monedas distintas y falta `fx` | 400 | `FX_REQUIRED` |
| Misma moneda y se envía `fx` | 400 | `FX_NOT_ALLOWED` |
| `fx` cero, negativo, de un billón (1e12) o más, o con más de 6 decimales | 400 | `INVALID_FX` |
| El monto convertido supera un billón | 400 | `INVALID_AMOUNT` |
| El monto convertido trunca a cero | 422 | `AMOUNT_TOO_SMALL` |
| El origen o el destino es una cuenta puente | 404 | `ACCOUNT_NOT_FOUND` |

Por ejemplo, el mismo pedido a pesos sin `fx`:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a14","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amount":100.00,"currency":"USD"}'
```

```json
{"code":"FX_REQUIRED","message":"fx is required to transfer from USD to ARS.","traceId":"da4a07a19a9a6f247c60fae373882d05"}
```

No se debita nada a cambio de cero. USD 0.01 a 0.5 son 0.005 pesos chilenos, que truncan a 0:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a27","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-CLP-1","amount":0.01,"currency":"USD","fx":0.5}'
```

```json
{"code":"AMOUNT_TOO_SMALL","message":"The converted amount is less than the smallest unit of CLP.","traceId":"36351de2c9090f4a9b6870893b45a538"}
```

Un `fx` absurdo es un error del pedido, no una falla de la API:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a28","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amount":100.00,"currency":"USD","fx":5e27}'
```

```json
{"code":"INVALID_FX","message":"fx must be greater than zero and less than 1000000000000, with at most 6 decimals.","traceId":"48dd73535f7f440a981273d423a4fd5b"}
```

El mismo límite de un billón vale para el resultado ([por qué](docs/decisions/ADR-015-truncar-al-convertir.md)). USD 100.00 a 20000000000 serían ARS 2000000000000.00:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a29","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-ARS-1","amount":100.00,"currency":"USD","fx":20000000000}'
```

```json
{"code":"INVALID_AMOUNT","message":"The converted amount (amount times fx) must be at most 1000000000000 ARS.","traceId":"3656a78433150985b9cb16f7a9b0476e"}
```

### Origen del fx

El enunciado define que `fx` llega en el pedido, y así está implementado: se valida que sea mayor que 0 y con hasta 6 decimales, pero no que sea una cotización real.

En producción, la cotización la daría un servicio de FX de la empresa. Integrarlo está fuera del alcance del enunciado. Para hacerlo:

- El pedido traería, en vez del número, el ID de una cotización con vencimiento.
- La cotización se consultaría antes de abrir la transacción, para no tener cuentas bloqueadas mientras el servicio responde.
- Si el servicio no está disponible, la transferencia se rechaza.

El `fx` aplicado ya queda guardado en cada transferencia, para auditar y conciliar.

### El ledger: partida doble y cuentas puente

Cada transferencia guarda **asientos**: qué cuenta se debitó, cuál se acreditó y por cuánto. Dentro de la misma moneda son dos. En una conversión, dólares y pesos no se pueden compensar entre sí, así que cada moneda se cierra contra su **cuenta puente**. Pasar USD 100.00 de `ACC-USD-1` a `ACC-ARS-1` con `fx` 1000 son cuatro:

| Asiento | Cuenta | Importe |
|---|---|---|
| Débito | `ACC-USD-1` | USD 100.00 |
| Crédito | `FX-BRIDGE-USD` | USD 100.00 |
| Débito | `FX-BRIDGE-ARS` | ARS 100000.00 |
| Crédito | `ACC-ARS-1` | ARS 100000.00 |

En cada moneda, los créditos menos los débitos dan cero. Las puentes no tienen un saldo que se actualice: su posición es la suma de sus asientos, así las conversiones no hacen fila sobre una misma cuenta. Lo que se descarta al truncar no genera un asiento.

Para ver los asientos de los ejemplos anteriores:

```bash
docker compose exec db psql -U treasury_app -d treasury -c "SELECT direction, account_id, amount, currency FROM ledger_entries ORDER BY created_at, currency DESC, direction DESC"
```

```
 direction |  account_id   |   amount    | currency
-----------+---------------+-------------+----------
 Debit     | ACC-USD-1     |    100.0000 | USD
 Credit    | ACC-USD-2     |    100.0000 | USD
 Debit     | ACC-USD-2     |    600.0000 | USD
 Credit    | ACC-USD-1     |    600.0000 | USD
 Debit     | ACC-USD-1     |    100.0000 | USD
 Credit    | FX-BRIDGE-USD |    100.0000 | USD
 Debit     | FX-BRIDGE-ARS | 100000.0000 | ARS
 Credit    | ACC-ARS-1     | 100000.0000 | ARS
 Debit     | ACC-USD-1     |      1.0000 | USD
 Credit    | FX-BRIDGE-USD |      1.0000 | USD
 Debit     | FX-BRIDGE-CLP |    950.0000 | CLP
 Credit    | ACC-CLP-1     |    950.0000 | CLP
(12 rows)
```

Los créditos menos los débitos dan cero en cada moneda ([por qué](docs/decisions/ADR-012-partida-doble-y-cuentas-puente.md)):

```bash
docker compose exec db psql -U treasury_app -d treasury -c "SELECT currency, SUM(CASE direction WHEN 'Credit' THEN amount ELSE -amount END) FROM ledger_entries GROUP BY currency"
```

```
 currency |  sum
----------+--------
 CLP      | 0.0000
 ARS      | 0.0000
 USD      | 0.0000
(3 rows)
```

La suma de los asientos de cada cuenta puente es la posición de cambio: después de estos ejemplos, `FX-BRIDGE-USD` suma +101 (dólares comprados), `FX-BRIDGE-ARS` −100000 y `FX-BRIDGE-CLP` −950 (pesos entregados).

### Muchas transferencias a la vez

`ACC-USD-2` recibe USD 500.00 y después le piden cien transferencias simultáneas de USD 10.00. Alcanza para cincuenta (Git Bash, Linux o macOS):

```bash
lote=$(printf '%08x' $(date +%s))
transferir() {
  curl -s -o /dev/null -w '%{http_code}\n' -X POST http://localhost:8080/transfers \
    -H "Content-Type: application/json" \
    -d "{\"operationId\":\"$lote-0000-4000-8000-$(printf '%012d' $1)\",\"sourceAccountId\":\"$2\",\"targetAccountId\":\"$3\",\"amount\":$4,\"currency\":\"USD\"}"
}
transferir 0 ACC-USD-1 ACC-USD-2 500.00
for i in $(seq 1 100); do transferir $i ACC-USD-2 ACC-USD-1 10.00 & done | sort | uniq -c
```

```
201
     50 201
     50 422
```

El primer `201` son los USD 500.00. Los cincuenta rechazos son `INSUFFICIENT_FUNDS`, y los saldos vuelven a donde estaban. Para comprobar que no se perdió nada, a cada saldo se le restan sus asientos, y tiene que dar el [saldo inicial](#consultar-una-cuenta):

```bash
docker compose exec db psql -U treasury_app -d treasury -c "SELECT a.id, a.balance, a.balance - COALESCE(SUM(CASE e.direction WHEN 'Credit' THEN e.amount ELSE -e.amount END), 0) AS saldo_inicial FROM accounts a LEFT JOIN ledger_entries e ON e.account_id = a.id WHERE a.kind = 'Customer' GROUP BY a.id ORDER BY a.id"
```

```
     id     |   balance    | saldo_inicial
------------+--------------+---------------
 ACC-ARS-1  | 1100000.0000 |  1000000.0000
 ACC-CLP-1  |     950.0000 |        0.0000
 ACC-FROZEN |    9999.0000 |     9999.0000
 ACC-USD-1  |   10399.0000 |    10000.0000
 ACC-USD-2  |       0.0000 |      500.0000
(5 rows)
```

Las transferencias de una misma cuenta se hacen de a una ([cómo](docs/decisions/ADR-020-bloqueo-de-cuentas.md)). Si una cuenta sigue ocupada después de unos segundos, la respuesta es `409 CONCURRENCY_CONFLICT`. El límite de 3 s es por cada espera y no por pedido, así que un pedido puede tardar unos 6 s en responder. Para verlo, este comando la retiene durante 10 segundos:

```bash
docker compose exec db psql -U treasury_app -d treasury -c "BEGIN" -c "SELECT id FROM accounts WHERE id = 'ACC-USD-1' FOR UPDATE" -c "SELECT pg_sleep(10)" -c "ROLLBACK"
```

Mientras corre, en otra terminal:

```bash
curl -i -X POST http://localhost:8080/transfers \
  -H "Content-Type: application/json" \
  -d '{"operationId":"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a32","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100.00,"currency":"USD"}'
```

```json
{"code":"CONCURRENCY_CONFLICT","message":"The accounts were busy with other transfers. This attempt moved no money: retry it with the same operationId.","traceId":"f8cd854491ca70b9aa50452ec8dac702"}
```

Ese intento no movió dinero. Cuando termine el primer comando, el mismo `curl` responde `201`.

### Errores

Todo error responde `{ "code", "message", "traceId" }`. Programá contra `code`, que no cambia; `message` es para personas y puede cambiar ([por qué](docs/decisions/ADR-018-contrato-de-errores.md)).

| HTTP | Qué significa | `code` |
|---|---|---|
| 400 | El pedido está mal armado | `INVALID_REQUEST`, `INVALID_OPERATION_ID`, `INVALID_ACCOUNT_ID`, `SAME_ACCOUNT`, `INVALID_CURRENCY`, `INVALID_AMOUNT`, `FX_REQUIRED`, `FX_NOT_ALLOWED`, `INVALID_FX` |
| 404 | No existe | `ACCOUNT_NOT_FOUND`, `ROUTE_NOT_FOUND` |
| 405 | La ruta no admite ese método (mirá el header `Allow`) | `METHOD_NOT_ALLOWED` |
| 409 | El `operationId` ya se usó para otro pedido. **No lo reintentes:** corregí el pedido | `IDEMPOTENCY_KEY_REUSED` |
| 409 | Las cuentas estaban ocupadas y ese intento no movió dinero. **Reintentalo** con el mismo `operationId` | `CONCURRENCY_CONFLICT` |
| 413 | El cuerpo supera el límite del servidor (unos 30 MB) | `PAYLOAD_TOO_LARGE` |
| 415 | El cuerpo no se envió como `application/json` | `UNSUPPORTED_MEDIA_TYPE` |
| 422 | El pedido está bien, pero las cuentas no lo permiten | `ACCOUNT_FROZEN`, `CURRENCY_MISMATCH`, `AMOUNT_TOO_SMALL`, `INSUFFICIENT_FUNDS` |
| 500 | Falla de la API, sin detalles internos | `INTERNAL_ERROR` |

`INVALID_REQUEST` significa que el cuerpo no se pudo leer: está vacío, no es JSON válido, o un campo tiene un tipo inválido o un número fuera de rango. Un campo ausente o en `null` responde con el código de ese campo. `amount` y `fx` se aceptan como número o como texto (`"100.00"`), con punto decimal.

Un JSON cortado:

```bash
curl -i -X POST http://localhost:8080/transfers -H "Content-Type: application/json" -d '{'
```

```json
{"code":"INVALID_REQUEST","message":"The request could not be read: the body is missing, is not valid JSON, or has a field with the wrong type or out of range.","traceId":"a27d9afc2ece067d2e81991f7f030ffc"}
```

Un método que la ruta no admite responde `405` con `Allow: POST`:

```bash
curl -i http://localhost:8080/transfers
```

```json
{"code":"METHOD_NOT_ALLOWED","message":"This path does not accept the HTTP method. See the Allow header.","traceId":"39f86df43829cfc99ee9bfab6d6b6e0b"}
```

`/health` no usa este formato: responde `Healthy` o `Unhealthy` en texto.

### Documentación de la API

El documento OpenAPI está en <http://localhost:8080/openapi/v1.json>, con los códigos de error de cada respuesta y un pedido de ejemplo. La interfaz para explorarlo (Scalar) solo existe en Development: con la API corriendo [desde el IDE](#desde-el-ide-f5-o-dotnet-run), en <http://localhost:5080/scalar/v1>.

### Pedidos listos para usar

Los mismos pedidos están en [Treasury.Api.http](src/Treasury.Api/Treasury.Api.http), para ejecutarlos desde Visual Studio. Apunta al puerto 8080 de Docker; el archivo indica qué línea cambiar si la API corre con F5.

## Tests

**Solo con Docker**, los unitarios y los de arquitectura:

```bash
docker build --target test --progress=plain --no-cache-filter test .
```

Al final de la salida, cada proyecto muestra una línea `Passed!`.

**Todos**, incluidos los de integración contra un PostgreSQL real. Requieren el SDK de .NET 10 o posterior, el runtime de .NET 10 y Docker encendido:

```bash
dotnet test
```

Para omitir los de integración:

```bash
dotnet test --filter "Category!=Integration"
```

Entre los unitarios hay **tests de propiedades** del dinero ([CsCheck](https://github.com/AnthonyLloyd/CsCheck)): en lugar de unos pocos ejemplos, generan miles de montos y tipos de cambio y comprueban reglas como "nunca se acredita más que `amount × fx`" o "una transferencia rechazada no cambia ningún saldo". Los casos salen de una semilla fija, así que son los mismos en cada corrida. Para correr solo estos:

```bash
dotnet test --filter "FullyQualifiedName~Properties"
```

En GitHub, el [workflow de CI](.github/workflows/ci.yml) compila sin advertencias y corre todos los tests en cada push a `main` y en cada pull request.

## Prueba de carga

Lanza cientos de pedidos a la vez contra la API en Docker, mide cuánto tardan y comprueba en la base dónde quedó la plata. Con la API levantada (`docker compose up --build -d`), desde Git Bash:

```bash
bash scripts/load-concurrency.sh
```

| Escenario | Qué lanza | Qué exige |
|---|---|---|
| A | 200 transferencias de USD 10.00 desde `ACC-USD-2`, que tiene 500.00 | 50 × `201` y 150 × `422 INSUFFICIENT_FUNDS` |
| B | 100 copias del mismo `operationId` | un `201` y 99 × `200` con `Idempotent-Replayed: true` |
| C | 100 transferencias cruzadas entre USD y ARS | 100 × `201` |
| D | `ACC-USD-1` retenida 10 s y 20 transferencias esperándola | 20 × `409 CONCURRENCY_CONFLICT`, con `/health/ready` en `200` y en menos de 1 s mientras esperan |

Al final compara, cuenta por cuenta, el saldo menos sus asientos antes y después, cuenta las filas nuevas del ledger y revisa que los asientos sumen cero por moneda, que las cuentas puente sigan en 0 y que no haya saldos negativos. Termina así:

```
OK: invariantes verificadas
```

Si algo no se cumple, muestra cada `FALLA` y sale con código 1.

Cada escenario imprime también cuántas respuestas hubo por status, el tiempo total y la latencia: **p50** es el tiempo que no superó la mitad de los pedidos, y **p95**, el que no superó el 95 %. El escenario A en una corrida:

```
== A. 200 transferencias de USD 10.00 desde una cuenta que alcanza para 50 ==
  status (cantidad, código):
     50 201
    150 422
  tiempo total 1.99 s · p50 0.098 s · p95 0.858 s
```

**Los tiempos son de una máquina, no una promesa.** Cambian con el equipo y de una corrida a otra; lo que se exige son los status y los saldos. Todos los pedidos de un escenario salen de un solo `curl` en paralelo (`--parallel-immediate`, desde curl 7.68). Con un `curl` más viejo el script abre un proceso por pedido y lo avisa: la concurrencia real es menor.

Se puede correr varias veces sin reiniciar los datos. Deja movimientos en el ledger y `ACC-USD-2` con 1.00, así que antes de seguir los ejemplos de arriba conviene [reiniciar los datos](#reiniciar-los-datos). Admite una corrida a la vez por base: si hay otra, avisa y no hace nada. Nadie más debe usar la base mientras corre. `BASE_URL`, `CONCURRENCY` (50) y `TOTAL` (200) se cambian por variables de entorno.

El script usa solo `curl`, `docker compose` y las utilidades que trae Git Bash (en macOS, además, `perl` para medir el tiempo). Para perfiles de carga más elaborados, una alternativa es [k6](https://k6.io) (AGPL-3.0), que este proyecto no usa.

## Ver logs y trazas (opcional)

Levanta la API, la base y un visor web, sin configurar nada:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml up --build
```

Consultá una cuenta y abrí <http://localhost:18888>. En **Traces**, la consulta aparece a los pocos segundos.

Para apagar todo, incluido el visor:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml down
```

Con el `docker compose up --build` de siempre no hay visor y la API no exporta telemetría. Qué se registra, y cómo enviarlo a Dynatrace o a otro destino OTLP, está en [docs/observability.md](docs/observability.md).

## Apagar

`Ctrl+C` en la terminal de los logs, y después:

```bash
docker compose down
```

Los datos se conservan para la próxima vez.

## Reiniciar los datos

Borra la base y vuelve a los saldos iniciales:

```bash
docker compose down -v
docker compose up --build
```

## Problemas comunes

### El puerto 8080 está ocupado

El error dice `port is already allocated` o `address already in use`. Creá un archivo `.env` en la raíz del repositorio con otro puerto:

```
API_PORT=8081
```

Volvé a levantar y usá `http://localhost:8081` en los ejemplos.

### La API aparece como `unhealthy`

La API está corriendo pero no llega a la base. Vuelve sola a `healthy` cuando la base responde. Para levantarla:

```bash
docker compose up -d db
```

### La API se cierra al arrancar

Es intencional: si no puede preparar la base, no arranca. El motivo aparece en los logs:

```bash
docker compose logs api
```

[Desde el IDE](#desde-el-ide-f5-o-dotnet-run), el motivo aparece en la consola. Si es la cadena de conexión, el mensaje empieza así:

- `Missing configuration 'ConnectionStrings:Treasury'`: falta cargarla con `user-secrets`.
- `Configuration 'ConnectionStrings:Treasury' is not a valid connection string`: está mal escrita. Una contraseña con `;` va entre comillas simples (`Password='abc;def'`). El mensaje no repite la cadena, para no mostrar la contraseña.

Si el log nombra `CK_accounts_balance_non_negative`, la base tiene cuentas con saldo negativo creadas por una versión anterior. La migración no las corrige: en local, [reiniciá los datos](#reiniciar-los-datos).

Si el log nombra `IX_ledger_transactions_operation_id`, la base tiene transferencias con el mismo `operationId`, creadas por una versión que todavía lo permitía. La migración no borra ninguna, porque cada una movió dinero. Para verlas:

```bash
docker compose up -d db
docker compose exec db psql -U treasury_app -d treasury -c "SELECT operation_id, count(*) FROM ledger_transactions GROUP BY operation_id HAVING count(*) > 1"
```

En local, [reiniciá los datos](#reiniciar-los-datos) (`docker compose down -v`).

Si cambiaste las credenciales en `.env` después de la primera vez, [reiniciá los datos](#reiniciar-los-datos): se aplican solo al crear la base.

## Qué queda afuera

A propósito, porque el enunciado no lo pide. **Así como está, no se puede exponer:** cualquiera que llegue a la API puede mover dinero de cualquier cuenta. En producción haría falta:

- **Autenticación:** saber quién llama, con OAuth2/OIDC.
- **Autorización por cuenta:** que cada usuario debite solo sus cuentas, con límites por monto y doble aprobación.
- **Rate limiting:** un límite por cliente, en el gateway o en la API.

## Decisiones

| Tema | Decisión |
|---|---|
| Persistencia | [PostgreSQL con EF Core](docs/decisions/ADR-001-postgresql-con-ef-core.md) |
| Dinero | [`decimal` y `numeric`](docs/decisions/ADR-007-dinero-decimal-y-numeric.md), [se trunca al convertir](docs/decisions/ADR-015-truncar-al-convertir.md) |
| Ledger | [Inmutable](docs/decisions/ADR-011-ledger-inmutable.md) y [de partida doble](docs/decisions/ADR-012-partida-doble-y-cuentas-puente.md) |
| Transacción | [La abre el pipeline, no cada caso de uso](docs/decisions/ADR-009-pipeline-transaccional.md) |
| Concurrencia | [Bloqueo de cuentas en orden](docs/decisions/ADR-020-bloqueo-de-cuentas.md) |
| Reintentos | [Idempotencia por `operationId`](docs/decisions/ADR-019-idempotencia.md) |
| Errores | [`Result` en vez de excepciones](docs/decisions/ADR-008-result-en-vez-de-excepciones.md), con [un solo contrato](docs/decisions/ADR-018-contrato-de-errores.md) |

Las demás están en el [índice de decisiones](docs/decisions/ADR-000-indice-y-formato.md).

## Cómo está organizado

| Proyecto | Responsabilidad |
|---|---|
| [Treasury.Domain](src/Treasury.Domain) | Dinero, cuentas, transferencias y ledger, con todas las reglas. No depende de nada. |
| [Treasury.Application](src/Treasury.Application) | Casos de uso y las interfaces que necesitan. |
| [Treasury.Infrastructure](src/Treasury.Infrastructure) | PostgreSQL con EF Core. |
| [Treasury.Infrastructure.Bootstrap](src/Treasury.Infrastructure.Bootstrap) | Conecta todas las piezas al arrancar. |
| [Treasury.Api](src/Treasury.Api) | Endpoints HTTP. |
| [tests](tests) | Tests unitarios, de arquitectura y de integración contra PostgreSQL. |
| [scripts](scripts) | Prueba de carga. |
| [docs](docs) | Decisiones, observabilidad y [licencias](docs/dependencies-and-licenses.md). |
| [specs](specs) | Historias de usuario y [reglas del proyecto](specs/constitution.md). |
