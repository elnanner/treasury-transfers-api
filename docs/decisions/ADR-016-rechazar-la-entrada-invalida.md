# ADR-016: La entrada inválida se rechaza antes de tocar la base

## Contexto
Un pedido puede traer un monto de USD 10.005, de CLP 100.5 o una moneda `usd`. Hay que decidir si se corrige o se rechaza, y en qué momento.

## Decisión
- **No se corrige lo que manda el cliente.** Un monto con más decimales que su moneda es `INVALID_AMOUNT`, y una moneda que no esté escrita exactamente `USD`, `ARS` o `CLP` es `INVALID_CURRENCY`. `10.000` se acepta: es el mismo valor que `10.00`.
- **El monto tiene que ser mayor que cero y de hasta 1.000.000.000.000.** El tope es para lo que se pide y para lo que resulta de convertirlo ([ADR-015](ADR-015-truncar-al-convertir.md)), no para los saldos.
- **Todo se revisa en `CreateTransferCommand.Validate`**, que ejecuta `ValidationBehavior` antes de `TransactionBehavior`: un pedido mal formado no abre una transacción ni consulta la base.
- **Se informa un solo error**, en este orden: `operationId`, ids de cuenta, `currency`, `amount`, `fx`.

Las reglas del monto están en `Money.Create` y `Money.CreatePositive`, que devuelven un `Result`. `Money.Of` queda para los valores de la base y del dominio, donde un decimal de más es un bug y lanza una excepción.

## Alternativas
- **Redondear la entrada:** el cliente registra 10.005 y el ledger 10.01, o 10.00. La conciliación no cierra, y el error del sistema que arma los pedidos pasa inadvertido.
- **Validar en el handler:** ya habría una transacción abierta para un pedido que se sabe inválido de antemano.
- **Validar en el controller:** otro punto de entrada, como un consumidor de mensajes, se saltearía las reglas.
- **FluentValidation:** una dependencia para pocas reglas.

## Ganancia
Los pedidos inválidos no ocupan conexiones ni, cuando las transferencias bloqueen cuentas ([HU-09](../../specs/HU-09.md)), frenan a las demás. La respuesta no depende del estado de las cuentas ni de la base.

## Costo
Quien manda `10.005` tiene que decidir cómo redondear y reenviar. Con varios campos mal, los descubre de a uno.

## Mitigación
El mensaje del error dice el rango y los decimales que admite la moneda.

## Cuándo cambiaría
Si se sumaran monedas con otra cantidad de decimales, alcanza con agregarlas a `Currency`. Si los clientes armaran formularios, convendría devolver todos los errores juntos.
