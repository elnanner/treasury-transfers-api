#!/bin/sh
# Crea el usuario y la base de la API. POSTGRES_USER es superusuario y queda solo para administrar.
# La imagen de PostgreSQL ejecuta este script una única vez, cuando el volumen está vacío.
set -e

psql -v ON_ERROR_STOP=1 -v app_user="$APP_DB_USER" -v app_password="$APP_DB_PASSWORD" \
  --username "$POSTGRES_USER" --dbname postgres <<'SQL'
CREATE ROLE :"app_user" LOGIN PASSWORD :'app_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE treasury OWNER :"app_user";
SQL
