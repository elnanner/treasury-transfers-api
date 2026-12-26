# ADR-004: Mediador DispatchR con behaviors

## Contexto
Toda operación necesita lo mismo alrededor: registro, validación y transacción. Repetirlo en cada handler invita a que un día falte, y una transferencia sin transacción es un descuadre.

## Decisión
DispatchR 2.3.1. Cada caso de uso es un comando o consulta con un handler, y lo transversal vive en behaviors. Application referencia solo `DispatchR.Mediator.Abstractions`; el paquete completo está en Bootstrap. Hoy corre `LoggingBehavior`; validación y transacción llegan con la primera transferencia.

## Alternativas
- **MediatR 12.5.0:** es la última versión libre (Apache-2.0), más conocida, pero quedaría fija en una rama sin evolución.
- **MediatR 13 o posterior:** licencia comercial, innecesaria para lo que se usa.
- **Handlers inyectados y decoradores a mano:** sin librería, a cambio de escribir y mantener la composición.
- **Mediador propio:** más código para resolver algo ya resuelto.

## Ganancia
El código transversal se escribe una vez y en un orden explícito.

## Costo
- Comunidad chica y poca documentación.
- El paquete no declara su licencia (el repositorio es MIT), y existen paquetes de nombre parecido.
- Indirección: el controller no nombra al handler.
- Un behavior mal declarado se puede ignorar en silencio. Debe implementar `IPipelineBehavior<TRequest, ValueTask<TResponse>>`, y "solo comandos" se decide dentro del behavior, no como restricción genérica.
- Todos los casos de uso deben devolver `Result<T>`: `LoggingBehavior` lo exige con `where TResponse : IResult`. Uno que no lo haga impide arrancar. A cambio, lee el resultado sin convertirlo en objeto en cada pedido (0 bytes en vez de 32, medido con un behavior mínimo).

## Mitigación
Un test usa el registro real y falla si `LoggingBehavior` no corre. Otros fijan el orden y el paso de excepciones. La superficie usada son cuatro interfaces, y los nombres van uno a uno: `GetAccountQuery` y `GetAccountQueryHandler`.

## Cuándo cambiaría
Si el proyecto se abandonara, se migraría a handlers con decoradores o a otra librería con el mismo modelo.
