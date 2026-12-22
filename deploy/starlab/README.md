# Déployer l'API Core StarBank sur StarLab

Proposition pour Jules. L'API Core (`api-bancaire`) est l'API interne des employés : connexion du back-office,
clientèle, guichet, comptabilité, RH, administration et audit. Elle parle XML, tourne en HTTP sur le port 80 et
écoute en 10.10.20.20. Sa base est la base `starbank` de `db-core` (PostgreSQL 16, 10.10.40.10), vide aujourd'hui.

## Ce que contient ce dossier

| Fichier | Rôle |
|---|---|
| `compose.api-bancaire.yml` | Trois services qui **remplacent** le bloc `api-bancaire` (nginx) de `/opt/starlab/docker-compose.yml` |
| `db-core-roles.sql` | Crée les deux rôles StarBank dans `db-core` |
| `api-bancaire.env.exemple` | Modèle des variables de l'API (clés, connexion, compte d'amorçage) |
| `migrations.env.exemple` | Modèle de la connexion des migrations (rôle propriétaire) |

L'image est construite par Docker directement depuis le dépôt public GitHub (`src/ApiCore/Dockerfile`), à un
commit épinglé : rien à cloner, et aucun secret dans l'image.

## Qui fait quoi

| Étape | Qui | Pourquoi |
|---|---|---|
| 1. Route de retour de `db-core` | Jules | Sans elle, l'API ne joint pas la base (voir plus bas) |
| 2. Rôles PostgreSQL | felix | `docker exec db-core` lui est permis |
| 3. Fichiers de variables | felix | Dans `/opt/starlab/db/`, à lui : les secrets ne passent par personne d'autre |
| 4. Compose et premier lancement | Jules | `docker compose` et le fichier compose sont à lui |
| 5. Vérification, compte admin | felix | `docker logs`, `exec`, `restart api-bancaire` |

## Les conteneurs

- `api-bancaire-reseau` (alpine) porte l'adresse 10.10.20.20 et pose les routes vers `fw-banque`, comme le fait le
  bloc nginx actuel. C'est le seul à avoir `NET_ADMIN` et il ne fait rien d'autre.
- `api-bancaire` partage son réseau (`network_mode: service:…`). Il tourne sans root, sans aucune capacité, en
  lecture seule. Il garde le nom `api-bancaire` : les droits sudo de felix restent valables.
- `api-bancaire-migrations` se lance à la demande, met la base à jour et s'arrête. Il sort lui aussi en
  10.10.20.20, donc par le flux déjà ouvert vers 10.10.40.10:5432.

Si `api-bancaire-reseau` redémarre, il faut relancer `api-bancaire` ensuite (son réseau disparaît avec lui).

## Deux rôles PostgreSQL

- `starbank_proprietaire` possède la base et les tables. Il ne sert qu'aux migrations. Pas superutilisateur.
- `starbank_api` est le rôle de l'API. Il lit et écrit les données, mais ne possède aucune table : il ne peut
  donc pas retirer les déclencheurs qui rendent le journal d'audit en ajout seul (refus de `UPDATE`, `DELETE` et
  `TRUNCATE` sur `JournauxAudit`).

`bank_admin` reste le superutilisateur de `db-core` ; l'API ne l'utilise jamais.

## 1. Route de retour de db-core (Jules)

Constat : depuis `api-bancaire`, `nc -zv 10.10.40.10 5432` expire, alors que les routes de `api-bancaire` et la
règle `10.10.20.20 → 10.10.40.10:5432` de `fw-banque` sont en place. `db-core` n'a pas de route vers
10.10.20.0/24 : sa réponse part par la passerelle Docker au lieu de `fw-banque`, et se perd.

Correction proposée, sur le modèle de `api-bancaire` (seuls `cap_add` et `entrypoint` sont ajoutés) :

```yaml
  db-core:
    image: postgres:16-alpine
    container_name: db-core
    restart: unless-stopped
    env_file:
      - ./db/core.env
    cap_add:
      - NET_ADMIN
    entrypoint:
      - sh
      - -c
      - ip route replace 10.10.20.0/24 via 10.10.40.254 && exec docker-entrypoint.sh "$$@"
      - --
    command:
      - postgres
      - -c
      - listen_addresses=*
    networks:
      data-net:
        ipv4_address: 10.10.40.10
```

PostgreSQL lui-même tourne ensuite sous l'utilisateur `postgres`, sans cette capacité. Autre solution, sans
toucher `db-core` : une ligne dans `fw-banque`,
`iptables -t nat -A POSTROUTING -s 10.10.20.20 -d 10.10.40.10 -p tcp --dport 5432 -j MASQUERADE` ; mais la base
voit alors toutes les connexions venir de 10.10.40.254, et ne peut plus filtrer par adresse.

`db-portail` (10.10.40.20) n'a pas non plus de route vers 10.10.60.0/24 : le flux `svc-portail → db-portail`
a sans doute le même problème.

## 2. Rôles PostgreSQL (felix)

```sh
curl -fsSL -o /tmp/db-core-roles.sql \
  https://raw.githubusercontent.com/VISCHENZISCH/starbank-core-api/main/deploy/starlab/db-core-roles.sql
sudo docker cp /tmp/db-core-roles.sql db-core:/tmp/db-core-roles.sql
sudo docker exec db-core sh -c 'psql -U "$POSTGRES_USER" -d starbank -v ON_ERROR_STOP=1 -f /tmp/db-core-roles.sql && rm /tmp/db-core-roles.sql'
rm /tmp/db-core-roles.sql
```

(`docker cp` puis `docker exec db-core …` : ce sont les formes que les droits sudo de felix autorisent.)

Puis les mots de passe, saisis au clavier (ni dans l'historique du shell, ni dans la liste des processus) :

```sh
openssl rand -hex 24      # deux fois : un mot de passe par rôle, à garder pour l'étape 3
sudo docker exec -it db-core sh -c 'psql -U "$POSTGRES_USER" -d starbank'
#   \password starbank_proprietaire
#   \password starbank_api
#   \q
```

`-hex` plutôt que `-base64` : pas de `=`, `+` ni `/` dans la chaîne de connexion.

## 3. Fichiers de variables (felix)

Dans `/opt/starlab/db/`, à côté de `core.env` :

```sh
cd /opt/starlab/db
umask 077
nano starbank-migrations.env    # modèle : migrations.env.exemple
nano starbank-api.env           # modèle : api-bancaire.env.exemple
```

Les quatre clés de `starbank-api.env` se génèrent chacune avec `openssl rand -base64 32`. Elles ne vont ni dans
Git ni dans la base, et doivent être sauvegardées à part : en changer une a des effets (voir les commentaires
du modèle).

## 4. Compose et premier lancement (Jules)

Remplacer le bloc `api-bancaire:` de `/opt/starlab/docker-compose.yml` par les trois services de
`compose.api-bancaire.yml`, et mettre l'ancre `x-starbank-api` en haut du fichier. Puis :

```sh
cd /opt/starlab
docker compose up -d db-core                      # applique la route de retour (étape 1)
docker compose up -d api-bancaire-reseau          # remplace l'ancien conteneur nginx
docker compose run --rm api-bancaire-migrations
docker compose up -d --build api-bancaire
```

## 5. Vérifier (felix)

```sh
sudo docker exec api-bancaire-reseau nc -zv -w 3 10.10.40.10 5432   # si Jules l'ajoute aux droits sudo
sudo docker logs --tail 30 api-bancaire        # doit finir par « Now listening on: http://[::]:80 »
sudo docker exec server-web wget -qO- http://10.10.20.20/health   # doit répondre Healthy
```

La dernière commande passe par le flux 10.10.10.10 → 10.10.20.20:80 déjà ouvert dans `fw-banque`.

**Administrateur initial** : une fois connecté au back-office avec `admin` et le mot de passe provisoire
(changement imposé à la première connexion), retirer les deux lignes `Amorcage__…` de `starbank-api.env`, puis
`sudo docker restart api-bancaire`.

## Mettre à jour (Jules)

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
   `https://10.10.20.20/`, et `fw-banque` ouvre déjà 10.10.30.10 → 10.10.20.20:443. Quand le back-office sera
   déployé, il faudra choisir : un nginx avec certificat interne devant l'API, ou le back-office en HTTP sur le
   réseau interne. À décider ensemble à ce moment-là.
