# ADR-014: Cuándo se pide el `fx` y cómo se expresa

## Contexto
El `fx` es un precio que manda el cliente. Si se interpreta al revés, se redondea o se descarta en silencio, la plata que se mueve no es la que el cliente creyó pedir.

## Decisión
- **Convención:** `fx` son unidades de la moneda destino por 1 de la moneda origen. De USD a ARS, `1000` significa que USD 1 compra ARS 1000.
- **Obligatorio entre monedas distintas** (`FX_REQUIRED`): la API no tiene una fuente de cotizaciones ni supone una.
- **Prohibido entre cuentas de la misma moneda** (`FX_NOT_ALLOWED`).
- **Mayor que cero, menor que 1e12 y con hasta 6 decimales** (`INVALID_FX`). Se guarda en `numeric(18,6)`, tal como se aplicó ([por qué el máximo](ADR-015-truncar-al-convertir.md)).

Las dos primeras reglas dependen de las monedas de las cuentas, así que están en `FundsTransfer`. La tercera es parte de la forma del pedido y se revisa sin consultar la base ([ADR-013](ADR-013-reglas-en-el-dominio-y-orden-de-validacion.md)).

## Alternativas
- **Ignorar el `fx` entre cuentas de la misma moneda:** tolerante, pero quien lo manda cree que está convirtiendo. Probablemente se equivocó de cuenta, y conviene que se entere antes de mover plata.
- **Aceptar más decimales y redondear:** el ledger mostraría un cambio distinto del aplicado, y no se podría reconstruir el monto acreditado.
- **Que la API cotice:** necesita un proveedor y reglas de vigencia, fuera del alcance.

## Ganancia
Con el monto debitado y el `fx` guardado se vuelve a calcular el monto acreditado.

## Costo
Con 6 decimales, un cambio chico pierde precisión. Para pasar de ARS a USD a 1450 pesos por dólar, el `fx` exacto es 0.000689655… y hay que mandar `0.000690`: sobre ARS 14.500.000 se acreditan USD 10005.00 en vez de 10000.00.

## Mitigación
El cambio aplicado queda en el ledger, así que la diferencia se puede detectar y explicar.

## Cuándo cambiaría
Si hubiera conversiones de montos grandes hacia la moneda fuerte: más decimales, o cotizar siempre por par (USD/ARS) e indicar el sentido.
