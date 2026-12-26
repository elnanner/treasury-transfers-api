# HU-Q1: Calidad medible (propiedades, carga y mutación)

**Como** equipo técnico **quiero** evidencia de que las reglas del dinero y la concurrencia se sostienen **para** confiar en el ledger más allá de los ejemplos.

## Reglas
- **Propiedades** (CsCheck, semilla fija): ida y vuelta de montos, suma/resta identidad, el truncado nunca supera el valor exacto, escala de destino, conservación y balance del ledger, un rechazo nunca muta.
- **Carga** (`scripts/load-concurrency.sh`): 200 requests simultáneos; al final saldos >= 0, asientos suman cero por moneda, cantidad de transacciones = cantidad de 201, puentes en 0, sin 500.
- **Mutación** (Stryker.NET sobre Domain): puntaje objetivo >= 80 %; job opcional de CI.

## Criterios de aceptación
- **Dado** montos y fx generados al azar, **entonces** se cumplen las propiedades.
- **Dado** la ráfaga de carga, **entonces** el script termina con "OK: invariantes verificadas".
- **Dado** Stryker sobre Domain, **entonces** se informa el puntaje y los mutantes sobrevivientes analizados.
