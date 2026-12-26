# ADR-015: El monto convertido se trunca y tiene tope

## Contexto
USD 1.00 a 950.7 son CLP 950.7, y el peso chileno no tiene decimales. Hay que decidir qué pasa con la fracción.

Además, el `fx` lo manda el cliente y no tenía máximo. Un valor absurdo desbordaba `decimal` o las columnas, y la respuesta era un `500`: "falló la tesorería, reintentá", para un pedido que nunca va a andar.

## Decisión
`Money.ConvertTo` trunca hacia cero a los decimales de la moneda destino: se acreditan CLP 950. Nunca se acredita más que el valor exacto.

El débito en la cuenta puente usa el monto ya truncado, así que los asientos cierran en cada moneda ([ADR-012](ADR-012-partida-doble-y-cuentas-puente.md)). El residuo no se registra.

Si el resultado truncado es cero, es `AMOUNT_TOO_SMALL` (422): debitar sin acreditar sería quedarse con la plata del cliente. Es 422 y no 400 porque depende de las monedas de las dos cuentas.

Hay dos topes:

| Qué | Límite | Error | Dónde | Por qué |
|---|---|---|---|---|
| `fx` | menor que 1e12 | `INVALID_FX` (400) | `CreateTransferCommand.Validate`, sin tocar la base | `fx_rate` es `numeric(18,6)`: admite 12 dígitos enteros. Sin el tope, USD 0.01 con `fx` 1e12 daba un monto válido y un cambio que no se podía guardar |
| Monto convertido | hasta 1e12 | `INVALID_AMOUNT` (400) | `Money.ConvertTo` | Es el mismo tope del monto pedido ([ADR-016](ADR-016-rechazar-la-entrada-invalida.md)). Las columnas de dinero, `numeric(19,4)`, llegan casi a 1e15, así que queda margen para que crezcan los saldos |

Atrapar el overflow no alcanzaba: USD 1 con `fx` 5e27 entra en `decimal`, pero no en la columna.

## Alternativas
- **Redondear al más cercano:** acreditaría 951, más de lo que la conversión generó. Repetido miles de veces, lo paga la tesorería.
- **Redondeo bancario (al par):** reparte mejor el sesgo, pero a veces también entrega de más, y es más difícil de explicar al conciliar.
- **Registrar el residuo en una cuenta de diferencias:** contabilidad completa, a cambio de guardar fracciones que la moneda no puede representar.
- **Redondear hacia arriba cuando da cero:** USD 0.01 a 0.5 pagaría CLP 1, doscientas veces lo que vale.
- **Usar el límite de la columna como tope:** acepta conversiones más grandes, pero un solo crédito podría dejar un saldo que no admite el siguiente.
- **Solo atrapar el error de la base:** ya habría una transacción abierta, y no se distinguiría de un bug.

## Ganancia
Una regla simple, que se puede verificar a mano. Ningún `fx` termina en `500`.

## Costo
El sesgo es siempre en contra de quien recibe: menos de una unidad mínima por conversión.

Una conversión legítima de más de 1e12 se rechaza: USD 2.000 millones a 1000 son ARS 2e12.

Los topes limitan cada operación, no los saldos: haría falta acumular cerca de mil créditos máximos en una cuenta para superar la columna, y ese caso respondería `500` sin mover dinero.

## Mitigación
El `fx` y los dos montos quedan guardados, así que el residuo de cada operación se puede calcular. Los mensajes de error dicen el límite, y una conversión grande se puede partir.

## Cuándo cambiaría
Si un contrato o una norma exigieran otro redondeo, si el residuo acumulado hubiera que rendirlo o si la tesorería operara montos cercanos a los topes.
