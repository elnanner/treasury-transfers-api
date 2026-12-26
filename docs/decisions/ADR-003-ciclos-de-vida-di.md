# ADR-003: Ciclos de vida en la inyección de dependencias

## Contexto
Un `DbContext` recuerda las entidades que leyó y no admite uso concurrente. Si dos pedidos compartieran uno, un pedido podría decidir con el saldo que leyó el otro.

## Decisión
- **Scoped** (uno por pedido): `DbContext`, repositorios, handlers y behaviors. Dentro de un pedido todos usan el mismo `DbContext`, condición para compartir una transacción.
- **Singleton:** solo servicios sin estado, como `TimeProvider.System`.

`ValidateScopes` y `ValidateOnBuild` están activos en todos los entornos.

## Alternativas
- **Singleton para repositorios:** retendrían un `DbContext` para siempre (dependencia cautiva).
- **Transient:** cada clase tendría su propio `DbContext` y no compartirían transacción.

## Ganancia
Los pedidos quedan aislados, y un registro equivocado se detecta al arrancar.

## Costo
Un proceso en segundo plano no tiene un pedido asociado y debe crear su propio scope.

## Mitigación
Ya se aplica así en `InitializeTreasuryAsync`, que crea su scope para migrar.

## Cuándo cambiaría
Si crear el `DbContext` pesara en las mediciones, se evaluaría `AddDbContextPool`.
