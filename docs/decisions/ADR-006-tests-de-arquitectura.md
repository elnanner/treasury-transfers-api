# ADR-006: Tests de arquitectura

## Contexto
Las reglas de capas suelen romperse de a poco: alguien agrega una referencia para salir del paso y nadie lo nota en la revisión.

## Decisión
`Treasury.ArchitectureTests` comprueba en cada ejecución que:

- Domain usa solo la biblioteca base de .NET.
- Application no conoce EF Core, Npgsql, ASP.NET Core ni OpenTelemetry.
- Infrastructure no conoce la API ni Bootstrap.
- La API no conoce Infrastructure, y solo Bootstrap la referencia.

Se usa NetArchTest para dependencias por espacio de nombres y las referencias del ensamblado cuando hace falta un nombre exacto: por prefijo, `Treasury.Infrastructure` también coincide con `Treasury.Infrastructure.Bootstrap`.

## Alternativas
- **Solo convención y revisión:** gratis, y depende de la atención de cada uno.
- **Solo la configuración de los proyectos** ([ADR-002](ADR-002-capas-y-bootstrap.md)): impide compilar, pero se puede quitar sin que nada avise.

## Ganancia
La regla se cumple o el build falla.

## Costo
Un proyecto de tests y una dependencia más, cuyo paquete no declara la licencia (el repositorio es MIT).

## Mitigación
Son pocos tests, rápidos y sin base de datos.

## Cuándo cambiaría
Si NetArchTest dejara de mantenerse, los mismos controles se pueden escribir con reflexión.
