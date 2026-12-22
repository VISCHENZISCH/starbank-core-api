# Déployer l'API Core StarBank sur StarLab

Proposition pour Jules. L'API Core (`api-bancaire`) est l'API interne des employés : connexion du back-office,
clientèle, guichet, comptabilité, RH, administration et audit. Elle parle XML, tourne en HTTP sur le port 80 et
écoute en 10.10.20.20. Sa base PostgreSQL 17 est en 10.10.40.10.

## Ce que contient ce dossier

| Fichier | Rôle |
|---|---|
| `compose.api-bancaire.yml` | Les trois services à fusionner dans `/opt/starlab/docker-compose.yml` |
| `initdb/01-roles.sh` | Au premier démarrage de la base, crée le rôle limité `starbank_api` |
| `api-bancaire.env.exemple` | Modèle des variables de l'API (clés, connexion, compte d'amorçage) |
| `migrations.env.exemple` | Modèle de la connexion des migrations (rôle propriétaire) |

L'image est construite par Docker directement depuis le dépôt public GitHub (`src/ApiCore/Dockerfile`) :
rien à cloner, et aucun secret dans l'image.

## Deux rôles PostgreSQL

- `starbank_proprietaire` possède les tables. Il ne sert qu'aux migrations.
- `starbank_api` est le rôle de l'API. Il lit et écrit les données, mais ne possède aucune table : il ne peut
  donc pas retirer les déclencheurs qui rendent le journal d'audit en ajout seul (refus de `UPDATE`, `DELETE` et
  `TRUNCATE` sur `JournauxAudit`).

## Mise en place (une fois)

1. **Fichiers sur le VPS**, dans `/opt/starlab/starbank/` :

   ```sh
   sudo mkdir -p /opt/starlab/starbank/secrets /opt/starlab/starbank/initdb
   # copier initdb/01-roles.sh dans /opt/starlab/starbank/initdb/, exécutable (sinon postgres le « source »)
   sudo chmod 755 /opt/starlab/starbank/initdb/01-roles.sh
   cd /opt/starlab/starbank
   sudo sh -c 'openssl rand -base64 24 > secrets/starbank_proprietaire'
   sudo sh -c 'openssl rand -base64 24 > secrets/starbank_api'
   sudo chmod 600 secrets/*
   ```

2. **Variables** : créer `api-bancaire.env` et `migrations.env` à partir des deux modèles, en `chmod 600`.
   Les quatre clés se génèrent chacune avec `openssl rand -base64 32`. Elles ne vont ni dans Git ni dans la base,
   et doivent être sauvegardées à part : en changer une a des effets (voir les commentaires du modèle).

3. **Compose** : fusionner `compose.api-bancaire.yml` dans celui de StarLab.
   - Remplacer `reseau_app` et `reseau_donnees` par les réseaux StarLab de 10.10.20.0/24 et 10.10.40.0/24, et
     supprimer le bloc `networks:` de fin.
   - Si une base existe déjà en 10.10.40.10, omettre `db-bancaire` et créer les deux rôles à la main avec le SQL
     de `initdb/01-roles.sh`.
   - Remplacer `#main` par un commit précis (`#<sha>`), pour savoir exactement quelle version tourne.

4. **Premier lancement**, dans cet ordre :

   ```sh
   cd /opt/starlab
   docker compose up -d db-bancaire
   docker compose run --rm api-bancaire-migrations
   docker compose up -d --build api-bancaire
   ```

5. **Administrateur initial** : une fois connecté au back-office avec `admin` et le mot de passe provisoire
   (changement imposé à la première connexion), retirer les deux lignes `Amorcage__…` de `api-bancaire.env`,
   puis `docker compose up -d api-bancaire`.

## Vérifier

```sh
docker compose ps api-bancaire db-bancaire
docker logs --tail 30 api-bancaire        # doit finir par « Now listening on: http://[::]:80 »
docker exec server-web wget -qO- http://10.10.20.20/health   # doit répondre Healthy
```

La dernière commande passe par le flux 10.10.10.10 → 10.10.20.20:80 déjà ouvert dans `fw-banque`.

## Mettre à jour

Changer le commit dans `x-starbank-api` (`#<nouveau sha>`), puis :

```sh
docker compose build api-bancaire api-bancaire-migrations
docker compose run --rm api-bancaire-migrations
docker compose up -d api-bancaire
```

Revenir en arrière : remettre l'ancien commit et relancer les deux dernières commandes. Les migrations ne
s'annulent pas toutes seules ; une version plus ancienne fonctionne tant qu'aucune migration n'a supprimé de
colonne dont elle a besoin.

## Deux points d'attention

1. **Ne pas exposer l'API sur Internet.** Le bloc `location /api/` commenté dans la config nginx du site public
   (`starbank-web/deploy/nginx/starbank.conf`) enverrait `/api/` du site vers `api-bancaire` : la connexion des
   employés, l'administration et l'export du journal d'audit deviendraient accessibles depuis Internet. Il ne
   faut pas l'activer. Seul le serveur du back-office doit pouvoir joindre 10.10.20.20:80, et le flux
   10.10.10.10 → 10.10.20.20:80 de `fw-banque` peut être refermé une fois la vérification faite.
2. **HTTP ou HTTPS.** L'API parle HTTP sur le port 80. Le back-office est configuré aujourd'hui pour
   `https://10.10.20.20/`. Quand il sera déployé, il faudra choisir : un nginx avec certificat interne devant
   l'API, ou le back-office en HTTP sur le réseau interne. À décider ensemble à ce moment-là.
