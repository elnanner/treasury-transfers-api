# ADR-013: Reglas en el dominio y orden de validación

## Contexto
Si la regla "la moneda debe coincidir" estuviera en el handler de transferencias, otro caso de uso, como una devolución, podría olvidarla. Repetida en dos lugares, algún día cambiaría en uno solo.

## Decisión
Cada regla se escribe una vez, en el lugar que tiene los datos para decidirla:

| Orden | Qué se revisa | Dónde | HTTP |
|---|---|---|---|
| 1 | La forma del pedido | `CreateTransferCommand.Validate`, sin consultar la base | 400 |
| 2 | Que la operación no esté ya registrada | Handler ([ADR-019](ADR-019-idempotencia.md)) | 200 si es un reintento, 409 si el id se usó para otro pedido |
| 3 | Que existan la cuenta origen y la destino | Handler | 404 |
| 4 | Las reglas de negocio | `Account` y `FundsTransfer` | 422, o 400 si sobra o falta el `fx` |

- `Account.CanDebit` y `CanCredit` definen cuándo una cuenta puede operar (estado y moneda), y `CanAfford`, si le alcanza el saldo. Los usan `Debit` y `Credit`, y también `FundsTransfer`.
- El estado se define una sola vez, en `Account`: `CanDebit` y `CanCredit` rechazan una cuenta congelada con `ACCOUNT_FROZEN`. Ni el handler ni `FundsTransfer` lo consultan por su cuenta.
- Los dos tienen además una versión sin monto, que responde si la cuenta puede ser origen o destino. `FundsTransfer` las llama antes de mirar moneda y `fx`, porque el monto a acreditar recién se conoce después de convertir.
- El orden de las reglas es: origen congelada, destino congelada, moneda, `fx`, conversión y saldo ([ADR-017](ADR-017-saldo-suficiente.md)).
- "Origen y destino distintos" es parte de la forma del pedido (`SAME_ACCOUNT`, 400): se sabe sin consultar la base.
- `FundsTransfer` coordina las dos cuentas: **primero comprueba todo y crea la transacción del ledger, después cambia los saldos**. Un rechazo no deja un débito sin su crédito, ni siquiera en memoria.
- El handler busca, llama al dominio y agrega el resultado al ledger. No revisa moneda, estado ni saldo.

El orden es parte del contrato: ante varios problemas, el cliente recibe siempre el mismo código.

## Alternativas
- **Reglas en el handler:** todo a la vista en un archivo, pero cada caso de uso tiene que repetirlas.
- **FluentValidation:** cómodo para la forma del pedido, pero es una dependencia para pocas reglas.
- **Restricciones en la base:** útiles como última defensa, pero tarde para dar un error claro.

## Ganancia
Las reglas se prueban en milisegundos, sin base ni servidor.

## Costo
El estado y la moneda se evalúan más de una vez por transferencia: al comprobar y al mover el saldo. Son comparaciones en memoria. Además, `FundsTransfer` no impide por sí solo transferir de una cuenta a sí misma: un caso de uso nuevo tendría que validarlo en su pedido.

## Mitigación
Un test hace que la conversión falle después de aceptar el débito y comprueba que ninguna cuenta cambió.

## Cuándo cambiaría
Si las reglas dependieran del cliente o del país, se moverían a políticas configurables, siempre dentro del dominio.
