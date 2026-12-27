# ADR-001: PostgreSQL con EF Core en vez de un repositorio en memoria

## Contexto
El enunciado dice que un repositorio en memoria alcanza; no lo exige. Pero lo difícil de una transferencia es lo que la memoria no muestra: que un corte a mitad de camino no deje un débito sin su crédito, y que dos pedidos simultáneos no gasten el mismo saldo.

## Decisión
PostgreSQL 17 con EF Core, en Docker. No hay repositorio en memoria. El dinero se guarda en `numeric(19,4)` y el dominio le da la escala de su moneda. Las migraciones, con las cuentas del enunciado, se aplican al arrancar. Si fallan, la aplicación no arranca: es preferible una tesorería cerrada a una abierta sin un libro de saldos confiable.

La API se conecta con un usuario propio que no es superusuario. Es dueño de su base porque también aplica las migraciones.

## Alternativas
- **Repositorio en memoria:** sin dependencias, pero la atomicidad y la concurrencia serían simuladas.
- **SQLite:** sin servidor, pero sin `SELECT … FOR UPDATE`, sin un tipo decimal nativo y con las escrituras en serie.

## Ganancia
Transacciones, índice único para la idempotencia, bloqueo de filas y datos que sobreviven a un reinicio, todo comprobable con tests contra la base real.

## Costo
Hace falta Docker para ejecutar la solución y para los tests de integración.

## Mitigación
Un solo comando levanta todo. Los tests unitarios y de arquitectura no necesitan base.

## Cuándo cambiaría
- Si Docker no estuviera disponible, se puede escribir un repositorio en memoria detrás de `IAccountRepository`.
- Con cambios de esquema largos, las migraciones pasarían a un paso del despliegue, con un usuario distinto del de la API. Que arranquen varias instancias juntas ya está resuelto: migra una y las demás esperan ([ADR-020](ADR-020-bloqueo-de-cuentas.md)).
