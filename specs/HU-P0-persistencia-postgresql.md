# HU-P0: Persistencia real con PostgreSQL y EF Core

**Como** equipo de plataforma **quiero** persistir saldos, ledger y mensajes en una base real **para** sobrevivir reinicios y probar atomicidad, idempotencia y concurrencia de verdad.

## Contexto
El enunciado dice que un repositorio en memoria "alcanza": no lo exige. Con PostgreSQL hay transacciones reales, índice único, `FOR UPDATE` y `numeric`. Cuesta Docker; se mitiga con un solo comando (`docker compose up --build`) y tests unitarios que no lo necesitan (ADR-001).

## Reglas
- EF Core con Npgsql; una `IEntityTypeConfiguration<T>` por entidad (el dominio no lleva atributos de EF); dinero `numeric(19,4)`, `fx` `numeric(18,6)`; estado como texto.
- Una migración por cambio de esquema, aplicadas al arrancar; si fallan, la app **no** arranca (log Critical y se relanza la excepción).
- `TreasuryDbContext` traduce en un solo punto la violación del índice único (`23505`) a `DuplicateOperationException`.
- Las entidades leídas para modificar quedan trackeadas: no se usa `Update()` ni `Attach()`; `AsNoTracking()` solo en consultas.
- `Infrastructure.Bootstrap` es el único proyecto que referencia Infrastructure y registra el DI (Scoped para `DbContext`, repositorios y handlers) (ADR-002, ADR-003).
- Credenciales por variables de entorno; usuario de base propio (no superusuario).

## Criterios de aceptación
- **Dado** `docker compose up --build`, **entonces** aparecen la base con el seed y la API sana.
- **Dado** una base caída, **cuando** arranca la API, **entonces** termina con error.
- **Dado** un reinicio, **entonces** los saldos persisten y el seed no se duplica.
- **Dado** una transferencia, **entonces** el `UPDATE accounts` solo toca `balance` y `version`.

## Tests que la cubren
- Integración (Testcontainers.PostgreSql): consulta de cuentas, `/health`, SQL generado, índice único.
- Arquitectura: la API no referencia Infrastructure.
