# ADR-012: Ledger de partida doble y cuentas puente

## Contexto
El enunciado pide una transacción con el monto debitado y el acreditado. Alcanza para mostrar una transferencia, pero no para comprobar que el dinero no apareció ni desapareció.

## Decisión
Cada transacción tiene una cabecera, que es lo que ve el cliente, y asientos (`LedgerEntry`). Transferir USD 100 genera dos:

| Cuenta | Dirección | Monto |
|---|---|---|
| ACC-USD-1 | Debit | USD 100.00 |
| ACC-USD-2 | Credit | USD 100.00 |

`LedgerTransaction.Create` es la única forma de crear una transacción y exige dos cosas:
- los débitos y los créditos son iguales **en cada moneda**;
- la cabecera coincide con el asiento de la cuenta origen y con el de la destino.

Si algo no cierra, lanza `LedgerImbalanceException` y no se guarda nada.

**Convención:** `Debit` resta del saldo y `Credit` suma, como en un extracto bancario. En la contabilidad de una empresa, una cuenta de activo funciona al revés.

### Transferencias entre monedas
100 USD contra 100000 ARS no suman cero en ninguna moneda. Hay una cuenta puente por moneda, y cada conversión tiene cuatro asientos ([HU-02](../../specs/HU-02.md)):

| Cuenta | Dirección | Monto |
|---|---|---|
| ACC-USD-1 | Debit | USD 100.00 |
| FX-BRIDGE-USD | Credit | USD 100.00 |
| FX-BRIDGE-ARS | Debit | ARS 100000.00 |
| ACC-ARS-1 | Credit | ARS 100000.00 |

La suma de los asientos de cada puente es la posición de cambio de la tesorería. Las puentes no se pueden usar en la API (responden como una cuenta inexistente), y su saldo no se actualiza: si lo hiciera, todas las conversiones esperarían por la misma fila.

## Alternativas
- **Solo la cabecera:** más simple, pero un error se descubre comparando saldos a mano.
- **Partida doble sin cuentas puente:** evita cuentas internas, pero una conversión no cerraría por moneda y la posición de cambio no se podría consultar.

## Ganancia
Una sola consulta SQL detecta un descuadre en toda la base:

```sql
SELECT currency, SUM(CASE direction WHEN 'Credit' THEN amount ELSE -amount END)
FROM ledger_entries GROUP BY currency;
```

El resultado tiene que ser cero en cada moneda.

## Costo
Una tabla más y dos filas por transferencia (cuatro entre monedas).

## Mitigación
Los asientos no se exponen en la API: el contrato sigue siendo el del enunciado.

## Cuándo cambiaría
Si hubiera un sistema contable externo, los asientos se enviarían allí y acá quedaría solo la cabecera.
