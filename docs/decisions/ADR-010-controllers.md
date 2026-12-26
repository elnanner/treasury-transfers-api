# ADR-010: Controllers en vez de Minimal APIs

## Contexto
La API tiene pocas rutas y cualquiera de los dos estilos alcanza. Lo que importa es que HTTP quede en el borde y no contenga reglas.

## Decisión
Controllers con `[ApiController]`, uno por recurso. Cada acción traduce el pedido a un comando, lo envía al mediador y traduce el resultado a HTTP.

`POST /transfers` responde `201` sin encabezado `Location`, porque no existe un endpoint para consultar una transferencia.

`TransferResponse` es un tipo propio de la API: el dominio puede cambiar sin alterar el contrato. Ahí se definen el prefijo `tx-`, el estado en mayúsculas y la fecha en UTC con milisegundos.

## Alternativas
- **Minimal APIs:** menos código y arranque más rápido. Con más rutas hay que decidir cómo agruparlas.
- **FastEndpoints:** ordenado, pero otra dependencia.

## Ganancia
Una estructura conocida por cualquier equipo de .NET.

## Costo
`[ApiController]` responde por su cuenta algunos errores, con un formato que no es el nuestro. Hoy ocurre con un JSON mal formado.

## Mitigación
Los campos de texto del pedido admiten `null`, así un campo ausente llega a la validación del comando y responde con el contrato propio. El JSON mal formado se resuelve en [HU-10](../../specs/HU-10.md).

## Cuándo cambiaría
Si se midiera un costo de arranque importante, por ejemplo en funciones serverless.
