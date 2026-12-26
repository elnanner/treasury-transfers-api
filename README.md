# Treasury Transfers API

API de tesorería para mover dinero entre cuentas internas. Está hecha con .NET 10 y PostgreSQL.

**Qué funciona hoy:** levantar la API con su base y consultar el saldo de una cuenta. Las transferencias se agregan en los próximos pasos y este README crece con ellas.

## Requisitos

- Docker con Docker Compose, y Docker Desktop encendido si es tu caso.
- El puerto 8080 libre ([¿está ocupado?](#el-puerto-8080-está-ocupado)).

No hace falta instalar .NET ni PostgreSQL.

## Levantar

Desde la carpeta del repositorio:

```bash
docker compose up --build
```

La primera vez tarda más, porque descarga las imágenes. La base se crea sola, con las cuentas de ejemplo.

### Cómo saber que está lista

La terminal queda mostrando logs. En **otra terminal**:

```bash
curl http://localhost:8080/health
```

Cuando responde `Healthy`, la API está funcionando y llega a la base. Si todavía no conecta, esperá unos segundos y repetí.

> En Windows PowerShell usá `curl.exe` en lugar de `curl`. También podés abrir las direcciones en el navegador.

## Probar

Consultar una cuenta:

```bash
curl http://localhost:8080/accounts/ACC-USD-1
```

```json
{"id":"ACC-USD-1","currency":"USD","balance":10000.00}
```

Consultar una cuenta que no existe responde `404`:

```bash
curl -i http://localhost:8080/accounts/NOPE
```

```json
{"code":"ACCOUNT_NOT_FOUND","message":"Account 'NOPE' does not exist.","traceId":"cc32c494c16415d28133de3b2c64d080"}
```

Todos los errores tienen esa forma. El `traceId` cambia en cada pedido y sirve para encontrarlo en los logs. Una falla inesperada responde `500` con el código `INTERNAL_ERROR`, sin detalles internos.

Cuentas de ejemplo:

| Cuenta | Moneda | Saldo inicial |
|---|---|---|
| `ACC-USD-1` | USD | 10000.00 |
| `ACC-USD-2` | USD | 500.00 |
| `ACC-ARS-1` | ARS | 1000000.00 |
| `ACC-CLP-1` | CLP | 0 |

Los mismos pedidos están en [Treasury.Api.http](src/Treasury.Api/Treasury.Api.http), para ejecutarlos desde Visual Studio. Apunta al puerto 8080 de Docker; el archivo indica qué línea cambiar si la API corre con F5.

## Apagar

`Ctrl+C` en la terminal de los logs, y después:

```bash
docker compose down
```

Los datos se conservan para la próxima vez.

## Reiniciar los datos

Borra la base y vuelve a los saldos iniciales:

```bash
docker compose down -v
docker compose up --build
```

## Problemas comunes

### El puerto 8080 está ocupado

El error dice `port is already allocated` o `address already in use`. Creá un archivo `.env` en la raíz del repositorio con otro puerto:

```
API_PORT=8081
```

Volvé a levantar y usá `http://localhost:8081` en los ejemplos.

### La API aparece como `unhealthy`

La API está corriendo pero no llega a la base. Vuelve sola a `healthy` cuando la base responde. Para levantarla:

```bash
docker compose up -d db
```

### La API se cierra al arrancar

Es intencional: si no puede preparar la base, no arranca. El motivo aparece en los logs:

```bash
docker compose logs api
```

Si cambiaste las credenciales en `.env` después de la primera vez, [reiniciá los datos](#reiniciar-los-datos): se aplican solo al crear la base.

## Tests

**Solo con Docker**, los unitarios y los de arquitectura:

```bash
docker build --target test --progress=plain --no-cache-filter test .
```

Al final de la salida, cada proyecto muestra una línea `Passed!`.

**Todos**, incluidos los de integración contra un PostgreSQL real. Requieren el SDK de .NET 10 o posterior, el runtime de .NET 10 y Docker encendido:

```bash
dotnet test
```

Para omitir los de integración:

```bash
dotnet test --filter "Category!=Integration"
```

## Ver logs y trazas (opcional)

Levanta la API, la base y un visor web, sin configurar nada:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml up --build
```

Consultá una cuenta y abrí <http://localhost:18888>. En **Traces**, la consulta aparece a los pocos segundos.

Para apagar todo, incluido el visor:

```bash
docker compose -f docker-compose.yml -f docker-compose.observability.yml down
```

Con el `docker compose up --build` de siempre no hay visor y la API no exporta telemetría. Para usar otro puerto o enviarla a un destino externo, mirá [.env.example](.env.example).

## Desarrollo

Para correr la API desde el IDE o con `dotnet run`, levantá solo la base, publicada en el puerto 5433:

```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d db
dotnet user-secrets set "ConnectionStrings:Treasury" "Host=localhost;Port=5433;Database=treasury;Username=treasury_app;Password=local-app-only" --project src/Treasury.Api
dotnet run --project src/Treasury.Api
```

La API queda en `http://localhost:5080`, igual que con F5. Las contraseñas por defecto del compose son solo para uso local.

## Cómo está organizado

| Proyecto | Responsabilidad |
|---|---|
| [Treasury.Domain](src/Treasury.Domain) | Dinero, cuentas y errores de negocio. No depende de nada. |
| [Treasury.Application](src/Treasury.Application) | Casos de uso y las interfaces que necesitan. |
| [Treasury.Infrastructure](src/Treasury.Infrastructure) | PostgreSQL con EF Core. |
| [Treasury.Infrastructure.Bootstrap](src/Treasury.Infrastructure.Bootstrap) | Conecta todas las piezas al arrancar. |
| [Treasury.Api](src/Treasury.Api) | Endpoints HTTP. |

- [Decisiones de arquitectura](docs/decisions/ADR-000-indice-y-formato.md)
- [Reglas del proyecto](specs/constitution.md)
- [Dependencias y licencias](docs/dependencies-and-licenses.md)
