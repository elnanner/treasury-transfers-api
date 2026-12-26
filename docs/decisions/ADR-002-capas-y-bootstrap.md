# ADR-002: Capas y Bootstrap como único composition root

## Contexto
Alguien tiene que conectar las interfaces con sus implementaciones. Si lo hace la API, necesita referenciar Infrastructure, y desde ese momento un controller puede cambiar un saldo con el `DbContext` y saltearse las reglas del dominio.

## Decisión
Dependencias hacia adentro: `Domain` ← `Application` ← `Infrastructure` ← `Infrastructure.Bootstrap` ← `Api`. Bootstrap es el único proyecto que referencia Infrastructure y expone dos métodos: `AddTreasury` e `InitializeTreasuryAsync`.

Las referencias de .NET son transitivas, así que separar proyectos no alcanza. Hay dos barreras:

1. En Bootstrap, la referencia a Infrastructure y los paquetes llevan `PrivateAssets="compile;contentfiles;analyzers;build"`: quien usa Bootstrap recibe los ensamblados para ejecutar, pero no puede compilar contra ellos.
2. En la API, `DisableTransitiveProjectReferences` limita los proyectos visibles a los que nombra.

`PrivateAssets="all"` no sirve: también corta los paquetes de Infrastructure y EF Core no llega a la carpeta de salida. Con la configuración elegida, usar `TreasuryDbContext`, `DbContext` o `NpgsqlConnection` en la API no compila.

## Alternativas
- **Registro de dependencias dentro de Infrastructure:** un proyecto menos, pero la API tiene que referenciarla.
- **Un solo proyecto con carpetas:** más simple, sin límites que el compilador pueda hacer cumplir.

## Ganancia
Las reglas del dinero no se pueden esquivar por accidente, y se prueban sin servidor ni base.

## Costo
Un proyecto más y una configuración de MSBuild poco conocida.

## Mitigación
Comentarios en los `.csproj` y un test que falla si la regla se rompe ([ADR-006](ADR-006-tests-de-arquitectura.md)).

## Cuándo cambiaría
Si el servicio se redujera a un CRUD, alcanzaría con un proyecto.
