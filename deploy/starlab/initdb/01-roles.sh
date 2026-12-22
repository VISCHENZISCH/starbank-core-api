#!/bin/sh
# Premier démarrage de db-bancaire seulement (docker-entrypoint-initdb.d) : crée le rôle limité de l'API.
# Les tables sont créées ensuite par les migrations, sous starbank_proprietaire : les droits par défaut
# ci-dessous les ouvrent à starbank_api au fur et à mesure. starbank_api ne possède aucune table, il ne peut
# donc pas retirer les déclencheurs qui rendent le journal d'audit en ajout seul.
set -eu

mot_de_passe=$(cat "$STARBANK_API_PASSWORD_FILE")

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
     -v mdp="$mot_de_passe" <<'SQL'
CREATE ROLE starbank_api LOGIN PASSWORD :'mdp';
GRANT CONNECT ON DATABASE starbank TO starbank_api;
GRANT USAGE ON SCHEMA public TO starbank_api;
ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO starbank_api;
ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO starbank_api;
SQL
