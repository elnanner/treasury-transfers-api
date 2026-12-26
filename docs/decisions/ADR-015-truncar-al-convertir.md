# ADR-015: El monto convertido se trunca

## Contexto
USD 1.00 a 950.7 son CLP 950.7, y el peso chileno no tiene decimales. Hay que decidir qué pasa con la fracción.

## Decisión
`Money.ConvertTo` trunca hacia cero a los decimales de la moneda destino: se acreditan CLP 950. Nunca se acredita más que el valor exacto.

El débito en la cuenta puente usa el monto ya truncado, así que los asientos cierran en cada moneda ([ADR-012](ADR-012-partida-doble-y-cuentas-puente.md)). El residuo no se registra.

## Alternativas
- **Redondear al más cercano:** acreditaría 951, más de lo que la conversión generó. Repetido miles de veces, lo paga la tesorería.
- **Redondeo bancario (al par):** reparte mejor el sesgo, pero a veces también entrega de más, y es más difícil de explicar al conciliar.
- **Registrar el residuo en una cuenta de diferencias:** contabilidad completa, a cambio de guardar fracciones que la moneda no puede representar.

## Ganancia
Una regla simple, que se puede verificar a mano.

## Costo
El sesgo es siempre en contra de quien recibe: menos de una unidad mínima por conversión.

## Mitigación
El `fx` y los dos montos quedan guardados, así que el residuo de cada operación se puede calcular.

## Cuándo cambiaría
Si un contrato o una norma exigieran otro redondeo, o el residuo acumulado hubiera que rendirlo.
