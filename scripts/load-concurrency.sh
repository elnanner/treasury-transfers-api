#!/usr/bin/env bash
# Prueba de carga y concurrencia contra la API levantada con "docker compose up".
# Mide con ráfagas reales y comprueba en la base dónde quedó la plata. Sale con 1 si algo falla.
# Se puede correr varias veces sobre la misma base, de a una corrida por vez. Supone que nadie más la usa mientras corre.
#
#   bash scripts/load-concurrency.sh
#   BASE_URL=http://localhost:8081 CONCURRENCY=50 TOTAL=200 bash scripts/load-concurrency.sh
set -u -o pipefail
export LC_ALL=C

BASE_URL=${BASE_URL:-http://localhost:${API_PORT:-8080}}
CONCURRENCY=${CONCURRENCY:-50}
TOTAL=${TOTAL:-200}

# Saldo de ACC-USD-2 antes del escenario A: alcanza para exactamente 50 débitos de USD 10.00.
FUNDS=500
AFFORDABLE=50
COPIES=100
CROSSED=100
# Igual que Database:MaxPoolSize: con esta cantidad esperando, la API no tiene ninguna conexión libre.
HELD=20
HOLD_SECONDS=10

cd "$(dirname "$0")/.." || exit 1
work=$(mktemp -d) || exit 1
guard=             # proceso que sostiene la reserva de la base

# Matar al cliente de docker no cierra la sesión en PostgreSQL: hay que terminarla desde la base, esté vivo o no el
# cliente. Un Ctrl+C lo mata antes de llegar acá. Se filtra también por el pid de la sesión de esta corrida: una que
# encontró la base ocupada no suelta la reserva de la otra.
release() {
  local pid
  pid=$(awk '$1 == "LOCKED" { print $2 }' "$work/guard.out" 2>/dev/null | tr -d '\r')
  [ -n "$pid" ] || return 0
  # 'load-holder' queda si se corta durante D. Solo es de esta corrida mientras la reserva siga siendo suya.
  db "SELECT pg_terminate_backend(pid) FROM pg_stat_activity
      WHERE (application_name = 'load-guard' AND pid = $pid)
         OR (application_name = 'load-holder'
             AND EXISTS (SELECT 1 FROM pg_stat_activity WHERE application_name = 'load-guard' AND pid = $pid))" > /dev/null
}
trap 'release; kill $(jobs -p) 2>/dev/null; wait 2>/dev/null; rm -rf "$work"' EXIT
trap 'exit 130' INT TERM

failures=0
created=0          # respuestas 201 de toda la corrida
created_fx=0       # las que además convierten moneda: 4 asientos en lugar de 2

fail() { echo "FALLA: $*"; failures=$((failures + 1)); }
abort() { echo "FALLA: $*"; exit 1; }
check() { # descripción, esperado, obtenido
  if [ "$2" = "$3" ]; then echo "  ok     $1: $3"; else fail "$1: se esperaba $2 y hay $3"; fi
}

PSQL='psql -X -q -At -F " " -v ON_ERROR_STOP=1 -U "$APP_DB_USER" -d treasury'
db() { docker compose exec -T db sh -c "$PSQL" <<< "$1" | tr -d '\r'; }

# Un operationId nuevo en cada corrida: el prefijo identifica la corrida y el sufijo, el pedido.
run=$(printf '%08x-%04x-4%03x-8000' "$(date +%s)" $((RANDOM % 65536)) $((RANDOM % 4096)))
next=0
new_id() { next=$((next + 1)); printf -v id '%012d' "$next"; }

request() { # archivo, operationId, origen, destino, monto, moneda, fx (opcional)
  printf '{"operationId":"%s","sourceAccountId":"%s","targetAccountId":"%s","amount":%s,"currency":"%s"%s}' \
    "$2" "$3" "$4" "$5" "$6" "${7:+,\"fx\":$7}" > "$work/$1.json"
}

# Envía los pedidos cuyos nombres recibe en un archivo. Deja en <escenario>.out una línea por pedido: nombre, status y segundos.
# Un solo curl con todos los pedidos: un proceso por pedido tarda tanto en abrirse (sobre todo en Windows) que la ráfaga
# termina llegando casi de a uno, y así no prueba la concurrencia.
if curl --parallel --parallel-immediate --version > /dev/null 2>&1; then
  parallel=yes
else
  parallel=no
  echo "AVISO: este curl no admite --parallel-immediate. Se abre un proceso por pedido: la concurrencia real va a ser menor."
fi

burst() { # escenario, concurrencia
  if [ "$parallel" = yes ]; then
    ( cd "$work" || exit 1
      separator=
      while read -r name; do
        # "next" separa un pedido del siguiente. Al final dejaría un pedido vacío.
        printf '%s' "$separator"
        separator=$'next\n'
        printf 'url = "%s/transfers"\nheader = "Content-Type: application/json"\ndata = "@%s.json"\n' "$BASE_URL" "$name"
        printf 'output = "%s.body"\ndump-header = "%s.headers"\nmax-time = 60\n' "$name" "$name"
        printf 'write-out = "%s %%{http_code} %%{time_total}\\n"\n' "$name"
      done < "$1.ids" > "$1.curl"
      curl -s --parallel --parallel-immediate --parallel-max "$2" -K "$1.curl" | tr -d '\r' > "$1.out" )
  else
    ( cd "$work" && xargs -P "$2" -I{} curl -s --max-time 60 -o {}.body -D {}.headers \
        -w '{} %{http_code} %{time_total}\n' -H 'Content-Type: application/json' \
        -d @{}.json "$BASE_URL/transfers" < "$1.ids" | tr -d '\r' > "$1.out" )
  fi
}

count() { awk -v code="$2" '$2 == code' "$work/$1.out" | wc -l | tr -d ' '; }

report() { # escenario, milisegundos totales
  echo "  status (cantidad, código):"
  awk '{ print $2 }' "$work/$1.out" | sort | uniq -c
  awk '{ print $3 }' "$work/$1.out" | sort -n | awk -v total="$2" '
    { t[NR] = $1 }
    function rank(p,   i) { i = int(p * NR / 100); if (i * 100 < p * NR) i++; return t[i] }
    END { printf "  tiempo total %.2f s · p50 %.3f s · p95 %.3f s\n", total / 1000, rank(50), rank(95) }'
}

# Milisegundos. El date de macOS no entiende %3N y devuelve letras.
now() {
  local t
  t=$(date +%s%3N)
  case $t in
    *[!0-9]*) perl -MTime::HiRes=time -e 'printf "%d\n", time * 1000' ;;
    *) echo "$t" ;;
  esac
}

run_scenario() { # escenario, concurrencia
  local start
  start=$(now)
  burst "$1" "$2"
  report "$1" $(($(now) - start))
  created=$((created + $(count "$1" 201)))
}

# Saldo menos asientos de cada cuenta de cliente. Si ninguna transferencia pisó a otra, no cambia nunca:
# es lo mismo que "saldo antes + asientos nuevos = saldo después".
snapshot() {
  db "SELECT a.id, a.balance - COALESCE(SUM(CASE e.direction WHEN 'Credit' THEN e.amount ELSE -e.amount END), 0)
      FROM accounts a LEFT JOIN ledger_entries e ON e.account_id = a.id
      WHERE a.kind = 'Customer' GROUP BY a.id ORDER BY a.id"
}
rows() { db "SELECT (SELECT count(*) FROM ledger_transactions), (SELECT count(*) FROM ledger_entries)"; }
balance() { db "SELECT balance::numeric(19,2) FROM accounts WHERE id = '$1'"; }

# Dos corridas a la vez se mezclan los saldos y las filas. La primera reserva la base con un bloqueo de PostgreSQL,
# que dura lo que dure su sesión; 120 s es el máximo si el script muere sin poder cerrarla.
docker compose exec -T db sh -c "$PSQL" > "$work/guard.out" 2>&1 <<SQL &
SET application_name = 'load-guard';
SELECT pg_try_advisory_lock(7265317710) AS acquired \gset
\if :acquired
SELECT 'LOCKED', pg_backend_pid();
SELECT pg_sleep(120);
\else
SELECT 'BUSY';
\endif
SQL
guard=$!

answered=
deadline=$((SECONDS + 10))
while [ "$SECONDS" -lt "$deadline" ]; do
  if grep -qE '^(LOCKED|BUSY)' "$work/guard.out"; then answered=yes; break; fi
  kill -0 "$guard" 2>/dev/null || break
  sleep 0.1
done
grep -q '^BUSY' "$work/guard.out" \
  && abort "otra corrida de este script está usando la base. Esperá a que termine y probá de nuevo"
# Se mira de nuevo: psql pudo responder justo antes de terminar.
[ -n "$answered" ] || grep -q '^LOCKED' "$work/guard.out" \
  || abort "no se pudo reservar la base: $(cat "$work/guard.out")"

echo "== Antes de empezar =="
[ "$TOTAL" -ge "$AFFORDABLE" ] || abort "TOTAL tiene que ser $AFFORDABLE o más"
ready=$(curl -s -o /dev/null --max-time 5 -w '%{http_code}' "$BASE_URL/health/ready")
[ "$ready" = 200 ] || abort "$BASE_URL/health/ready respondió $ready: levantá la API con docker compose up --build -d"
enough=$(db "SELECT (SELECT balance >= 1000 FROM accounts WHERE id = 'ACC-USD-1') AND (SELECT balance >= 50000 FROM accounts WHERE id = 'ACC-ARS-1')") \
  || abort "no se pudo consultar la base con docker compose exec"
[ "$enough" = t ] || abort "faltan fondos en ACC-USD-1 o ACC-ARS-1: reiniciá los datos con docker compose down -v"
snapshot > "$work/before" || abort "no se pudieron leer los saldos"
read -r transactions_before entries_before <<< "$(rows)"
echo "  filas del ledger: $transactions_before transacciones, $entries_before asientos"

# La base no tiene por qué ser nueva: se deja ACC-USD-2 en el saldo exacto con una transferencia normal.
read -r difference direction <<< "$(db "SELECT abs(balance - $FUNDS)::numeric(19,2), sign(balance - $FUNDS)::int FROM accounts WHERE id = 'ACC-USD-2'")"
if [ "$direction" != 0 ]; then
  new_id
  if [ "$direction" = 1 ]; then
    request "P$id" "$run-$id" ACC-USD-2 ACC-USD-1 "$difference" USD
  else
    request "P$id" "$run-$id" ACC-USD-1 ACC-USD-2 "$difference" USD
  fi
  echo "P$id" > "$work/P.ids"
  burst P 1
  [ "$(count P 201)" = 1 ] || abort "no se pudo preparar ACC-USD-2: $(cat "$work"/P*.body)"
  created=$((created + 1))
fi
check "saldo de ACC-USD-2 antes de A" "$FUNDS.00" "$(balance ACC-USD-2)"

echo
echo "== A. $TOTAL transferencias de USD 10.00 desde una cuenta que alcanza para $AFFORDABLE =="
for _ in $(seq 1 "$TOTAL"); do
  new_id
  request "A$id" "$run-$id" ACC-USD-2 ACC-USD-1 10.00 USD
  echo "A$id" >> "$work/A.ids"
done
run_scenario A "$CONCURRENCY"
check "201" "$AFFORDABLE" "$(count A 201)"
check "422" "$((TOTAL - AFFORDABLE))" "$(count A 422)"
check "rechazos con INSUFFICIENT_FUNDS" "$((TOTAL - AFFORDABLE))" \
  "$(grep -l '"code":"INSUFFICIENT_FUNDS"' "$work"/A*.body 2>/dev/null | wc -l | tr -d ' ')"
check "saldo final de ACC-USD-2" "0.00" "$(balance ACC-USD-2)"

echo
echo "== B. $COPIES copias del mismo operationId =="
new_id
repeated="$run-$id"
for copy in $(seq -w 1 "$COPIES"); do
  request "B$copy" "$repeated" ACC-USD-1 ACC-USD-2 1.00 USD
  echo "B$copy" >> "$work/B.ids"
done
run_scenario B "$CONCURRENCY"
check "201" 1 "$(count B 201)"
check "200" "$((COPIES - 1))" "$(count B 200)"
check "con Idempotent-Replayed: true" "$((COPIES - 1))" \
  "$(grep -il '^Idempotent-Replayed: true' "$work"/B*.headers 2>/dev/null | wc -l | tr -d ' ')"
check "ids de transferencia distintos en las respuestas" 1 \
  "$(grep -ho '"id":"[^"]*"' "$work"/B*.body | sort -u | wc -l | tr -d ' ')"
check "filas del ledger con ese operationId" 1 \
  "$(db "SELECT count(*) FROM ledger_transactions WHERE operation_id = '$repeated'")"

echo
echo "== C. $CROSSED transferencias cruzadas USD->ARS y ARS->USD =="
for i in $(seq 1 "$CROSSED"); do
  new_id
  if [ $((i % 2)) = 1 ]; then
    request "C$id" "$run-$id" ACC-USD-1 ACC-ARS-1 1.00 USD 1000
  else
    request "C$id" "$run-$id" ACC-ARS-1 ACC-USD-1 1000.00 ARS 0.001
  fi
  echo "C$id" >> "$work/C.ids"
done
run_scenario C "$CONCURRENCY"
check "201" "$CROSSED" "$(count C 201)"
created_fx=$((created_fx + $(count C 201)))

echo
echo "== D. ACC-USD-1 retenida ${HOLD_SECONDS} s y $HELD transferencias esperándola =="
docker compose exec -T db sh -c "$PSQL" > /dev/null <<SQL &
SET application_name = 'load-holder';
BEGIN;
SELECT id FROM accounts WHERE id = 'ACC-USD-1' FOR UPDATE;
SELECT pg_sleep($HOLD_SECONDS);
ROLLBACK;
SQL
holder=$!

# psql llega a pg_sleep recién después de que el SELECT ... FOR UPDATE le devolvió la fila.
locked=0
for _ in $(seq 1 50); do
  locked=$(db "SELECT count(*) FROM pg_stat_activity WHERE application_name = 'load-holder' AND wait_event = 'PgSleep'")
  [ "$locked" = 1 ] && break
  sleep 0.1
done

if [ "$locked" != 1 ]; then
  fail "psql no llegó a bloquear ACC-USD-1: no se lanzó ningún pedido"
else
  echo "  ok     psql tiene la fila bloqueada"
  for _ in $(seq 1 "$HELD"); do
    new_id
    request "D$id" "$run-$id" ACC-USD-1 ACC-USD-2 1.00 USD
    echo "D$id" >> "$work/D.ids"
  done
  start=$(now)
  burst D "$HELD" &
  sending=$!

  # El sondeo corre dentro del contenedor: un "docker compose exec" por consulta tardaría demasiado.
  waiting=$(docker compose exec -T -e HELD="$HELD" db sh -c '
    best=0
    for i in $(seq 1 60); do
      n=$(psql -X -At -U "$APP_DB_USER" -d treasury -c "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = '\''Lock'\''")
      [ "$n" -gt "$best" ] && best=$n
      [ "$best" -ge "$HELD" ] && break
      sleep 0.05
    done
    echo $best' < /dev/null | tr -d '\r')

  if [ "$waiting" -ge "$HELD" ]; then
    echo "  ok     conexiones esperando un bloqueo: $waiting"
    read -r health health_time <<< "$(curl -s -o /dev/null --max-time 20 -w '%{http_code} %{time_total}' "$BASE_URL/health/ready")"
    check "/health/ready durante la espera" 200 "$health"
    # Con el chequeo dentro del pool también daba 200, pero recién cuando se liberaba una conexión, unos 3 s después.
    if awk -v t="$health_time" 'BEGIN { exit !(t < 1) }'; then
      echo "  ok     respondió en $health_time s (menos de 1 s)"
    else
      fail "/health/ready tardó $health_time s: tiene que responder en menos de 1 s"
    fi
    if kill -0 "$sending" 2>/dev/null; then
      echo "  ok     las transferencias seguían esperando cuando respondió"
    else
      fail "/health/ready respondió después de la espera: no probó nada"
    fi
  else
    fail "nunca hubo $HELD conexiones esperando (máximo $waiting): el escenario no probó nada"
  fi

  wait "$sending"
  report D $(($(now) - start))
  created=$((created + $(count D 201)))
  check "409" "$HELD" "$(count D 409)"
  check "rechazos con CONCURRENCY_CONFLICT" "$HELD" \
    "$(grep -l '"code":"CONCURRENCY_CONFLICT"' "$work"/D*.body 2>/dev/null | wc -l | tr -d ' ')"
  # El límite es de 3 s por espera, no por pedido: quien no es el primero de la fila puede esperar dos veces.
  check "respuestas entre 2.9 y 7 s" "$HELD" "$(awk '$3 >= 2.9 && $3 <= 7' "$work/D.out" | wc -l | tr -d ' ')"
fi
wait "$holder" || fail "psql no terminó bien"

echo
echo "== Estado final de la plata =="
snapshot > "$work/after"
while read -r account expected <&3 && read -r same actual <&4; do
  check "$account, saldo - asientos (antes y después)" "$account $expected" "$same $actual"
done 3< "$work/before" 4< "$work/after"

read -r transactions_after entries_after <<< "$(rows)"
check "transacciones nuevas (una por cada 201)" "$created" "$((transactions_after - transactions_before))"
check "asientos nuevos (2 por transferencia, 4 por cada FX)" "$((2 * created + 2 * created_fx))" "$((entries_after - entries_before))"
check "monedas cuyos asientos no suman cero" 0 \
  "$(db "SELECT count(*) FROM (SELECT currency FROM ledger_entries GROUP BY currency
         HAVING SUM(CASE direction WHEN 'Credit' THEN amount ELSE -amount END) <> 0) AS unbalanced")"
check "cuentas puente con saldo distinto de cero" 0 "$(db "SELECT count(*) FROM accounts WHERE kind = 'FxBridge' AND balance <> 0")"
check "cuentas con saldo negativo" 0 "$(db "SELECT count(*) FROM accounts WHERE balance < 0")"

echo
if [ "$failures" = 0 ]; then
  echo "OK: invariantes verificadas"
else
  echo "ERROR: $failures verificaciones fallaron"
  exit 1
fi
