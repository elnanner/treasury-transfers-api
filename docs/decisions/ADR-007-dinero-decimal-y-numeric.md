# ADR-007: Dinero en `decimal` y `numeric`

## Contexto
Con `double`, `0.1 + 0.2` no da `0.3`. En tesorería eso es un centavo de diferencia que alguien tiene que buscar al cerrar el día.

## Decisión
`Money` une un `decimal` con su `Currency`, y ninguna operación mezcla monedas: sumar USD con ARS lanza una excepción. En la base, el monto es `numeric(19,4)` y la moneda va en su propia columna.

La cantidad de decimales la define la moneda (USD y ARS: 2, CLP: 0). `Money` aplica esa escala al leer, por eso la API responde `9900.00` aunque la base guarde `9900.0000`.

## Alternativas
- **`long` en centavos:** también exacto y más rápido, pero cada lectura de la base y cada conversión de moneda obligan a recordar la escala.
- **`double`:** inexacto en base 10.
- **Tipo `money` de PostgreSQL:** su formato depende de la configuración regional del servidor y no guarda la moneda.
- **Librería de dinero:** una dependencia para un tipo de pocas líneas.

## Ganancia
Aritmética exacta, y una columna que se puede leer y sumar directamente en SQL.

## Costo
- `decimal` es más lento que `long`.
- `numeric(19,4)` admite hasta 15 dígitos enteros. Un monto mayor falla en la base.
- Un cliente JavaScript puede perder precisión al leer un número JSON muy grande.

## Mitigación
La base rechaza el monto que no entra, y la transacción completa se deshace. Además, el monto que se pide tiene un tope de un billón con su propio error ([ADR-016](ADR-016-rechazar-la-entrada-invalida.md)); el resultado de una conversión todavía puede superar la columna ([HU-06](../../specs/HU-06.md)).

## Cuándo cambiaría
- Con monedas de más de cuatro decimales, como las cripto, habría que ampliar la columna.
- Si hubiera clientes que no leen decimales con exactitud, los montos viajarían como texto.
