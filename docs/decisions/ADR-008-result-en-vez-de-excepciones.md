# ADR-008: `Result<T>` para los errores de negocio

## Contexto
Que una transferencia se rechace es parte del trabajo diario, no una falla del sistema. Si cada rechazo fuera una excepción, no se distinguiría de una base caída y la firma del método no avisaría que puede ocurrir.

## Decisión
- **Rechazo esperado:** se devuelve un `Result<T>` con un `Error` (`Code`, `Message`, `Kind`). La API traduce `Kind` a HTTP en un solo lugar.
- **Bug o falla de infraestructura:** excepción, que termina en un 500 genérico.

`Result`, sin valor, es la respuesta de las reglas que solo permiten o rechazan, como `Account.CanDebit`.

`LedgerImbalanceException` es una excepción a propósito: un asiento que no cierra es un error nuestro, y el cliente no puede corregirlo.

`IResult<TSelf>` declara `Failure` como miembro estático abstracto. Así `ValidationBehavior` construye el rechazo de cualquier caso de uso sin reflexión.

## Alternativas
- **Excepciones de dominio:** menos código en cada llamada, pero el rechazo queda oculto en la firma y cuesta más en ejecución.
- **ErrorOr o FluentResults:** resuelven lo mismo con más funciones de las que se usan y una dependencia dentro del dominio.

## Ganancia
Cada firma dice que la operación puede rechazarse, y una alerta por excepciones significa que hay algo para arreglar.

## Costo
Quien llama tiene que revisar el resultado, y el compilador no avisa si lo ignora.

## Mitigación
Leer `Value` en un resultado fallido lanza una excepción, y `default` nunca cuenta como éxito.

## Cuándo cambiaría
Si el lenguaje incorporara uniones de tipos, reemplazarían a `Result<T>`.
