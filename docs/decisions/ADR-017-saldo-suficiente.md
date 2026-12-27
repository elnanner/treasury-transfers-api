# ADR-017: El saldo se revisa al final y la base no admite negativos

## Contexto
La tesorería no debita más de lo que la cuenta tiene. Pedir USD 500.01 de una cuenta con USD 500.00 se rechaza sin dejar rastro, y pedir 500.00 la deja en 0.00.

Además, el orden de los errores es parte del contrato: a un pedido sin `fx` entre monedas distintas, fondear la cuenta no lo arregla. Por eso se informa `FX_REQUIRED` antes que `INSUFFICIENT_FUNDS`.

## Decisión
- La regla se escribe una sola vez, en `Account.CanAfford`. `CanDebit` sigue respondiendo estado y moneda.
- `Account.Debit` llama a `CanDebit` y después a `CanAfford`. `FundsTransfer` llama a `CanAfford` al final, después de la conversión y antes de cambiar cualquier saldo.
- La base tiene la restricción `CK_accounts_balance_non_negative` (`balance >= 0`), declarada en la configuración de EF, como red de seguridad.
- Si la restricción salta, **no** se traduce a `INSUFFICIENT_FUNDS`: el dominio dejó pasar algo que no debía, así que es un bug propio. Responde `500` y se registra como error.
- La migración falla si ya hay saldos negativos, y la API no arranca. No se corrigen solos: decidir qué pasó con esa plata no es trabajo de una migración. En local se resuelve con `docker compose down -v`, que borra los datos.

## Qué cubre la restricción y qué no
| Cubre | No cubre |
|---|---|
| Un bug que calcule un saldo negativo | Dos transferencias simultáneas que leen el mismo saldo ([ADR-020](ADR-020-bloqueo-de-cuentas.md)) |
| Un `UPDATE` a mano que deje una cuenta en negativo | Un saldo equivocado pero no negativo |

La carrera merece el detalle. Sin nada que los ponga en fila, dos pedidos simultáneos de USD 500.00 desde una cuenta con 500.00 leen el mismo saldo, pasan la regla y escriben 0.00 cada uno. La base acepta los dos, porque 0.00 es un saldo válido, y el ledger registra USD 1000 de salida. Lo evita el bloqueo de las cuentas, no esta restricción.

## Alternativas
- **El saldo dentro de `CanDebit(amount)`:** un solo método, pero habría que llamarlo después del `fx` y revisar la moneda por separado para no cambiar el orden.
- **Debitar y deshacer si quedó negativo:** depende de que la reversión nunca falle.
- **Solo la restricción de la base:** el cliente recibiría un error genérico, y las reglas quedarían fuera del dominio.
- **Solo el dominio:** una línea menos de defensa ante un bug o un cambio manual.

## Ganancia
La regla se prueba sin base, y un saldo negativo no se puede guardar aunque el código falle.

## Costo
La condición queda expresada dos veces, en el dominio y en la base. `CanDebit` puede aceptar un débito que `Debit` rechaza por saldo. Si algún día una cuenta admitiera sobregiro, hay que cambiar las dos, con una migración.

## Mitigación
Los tests fijan el orden de los errores, el borde del saldo, el rechazo de PostgreSQL y que la violación de la restricción termine en `500`.

## Cuándo cambiaría
Si hubiera cuentas con sobregiro autorizado, el límite pasaría a ser un dato de la cuenta y la restricción compararía contra él.
