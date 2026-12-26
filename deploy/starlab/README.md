# Déployer StarBank sur StarLab : API Core et back-office

Proposition pour Jules. L'API Core (`api-bancaire`) est l'API interne des employés : connexion du back-office,
clientèle, guichet, comptabilité, RH, administration et audit. Elle parle XML. Conformément à la topologie v2,
elle est servie en **HTTPS sur 10.10.20.20:443 par nginx + ASP.NET Core**, et seul le back-office
(`intranet-rh`, 10.10.30.10) la joint (flux 3). Sa base est la base `starbank` de `db-core` (PostgreSQL 16,
10.10.40.10), vide aujourd'hui (flux 4).

## Ce que contient ce dossier

| Fichier | Rôle |
|---|---|
| `compose.api-bancaire.yml` | Quatre services, dont la boîte de test des e-mails, qui **remplacent** le bloc `api-bancaire` (nginx) de `/opt/starlab/docker-compose.yml` |
| `nginx-api-bancaire.conf` | Config du nginx TLS devant l'API |
| `creer-certificat.sh` | Crée l'autorité interne StarLab et le certificat de 10.10.20.20 |
| `db-core-roles.sql` | Crée les trois rôles StarBank dans `db-core` |
| `api-bancaire.env.exemple` | Modèle des variables de l'API (clés, connexion, proxy de confiance, compte d'amorçage) |
| `mailpit.env.exemple` | Modèle du compte qui lit les e-mails de test |
| `migrations.env.exemple` | Modèle de la connexion des migrations (rôle propriétaire) |
| `POUR-JULES.md` | La prochaine mise à jour, étape par étape |
| `REDIS.md` | Ajouter Redis, le cache du back-office, à une installation existante |
| `redis.env.exemple` | Modèle du mot de passe de Redis |
| `compose.intranet-rh.yml` | Back-office et son cache Redis : trois services qui **remplacent** le bloc `intranet-rh` (partie 6) |
| `nginx-intranet-rh.conf` | Config du nginx TLS devant le back-office |
| `creer-certificat-intranet-rh.sh` | Certificat de 10.10.30.10, signé par la même autorité interne |
| `PORTAIL.md` | Mettre l'espace client en ligne, étape par étape, une fois tout le reste vérifié |
| `compose.svc-portail.yml` | Portail client et sa base : services qui **remplacent** les blocs `svc-portail` et `db-portail` |
| `nginx-svc-portail.conf`, `creer-certificat-svc-portail.sh` | TLS devant le portail |
| `db-portail-roles.sql` | Rôles et droits de `db-portail`, à lancer avant ses migrations |
| `portail.env.exemple`, `portail-migrations.env.exemple` | Modèles des connexions du portail et de ses migrations |

L'image est construite par Docker directement depuis le dépôt public GitHub (`src/ApiCore/Dockerfile`), à un
commit épinglé : rien à cloner, et aucun secret dans l'image.

## Qui fait quoi

| Étape | Qui | Pourquoi |
|---|---|---|
| 1. Réseau et volume : `db-core`, `db-portail`, `intranet-rh` | Jules | **À faire avant l'étape 2** : le volume nommé repart d'une base vide |
| 2. Rôles PostgreSQL | felix | `docker exec db-core` lui est permis |
| 3. Fichiers sur le VPS : variables, certificat, config nginx | felix | Dans `/opt/starlab/db/starbank/`, à lui : les secrets ne passent par personne d'autre |
| 4. Compose et premier lancement | Jules | `docker compose` et le fichier compose sont à lui |
| 5. Vérification | felix | `docker logs`, `exec intranet-rh`, `restart api-bancaire` |
| 6. Back-office, puis compte admin | felix (fichiers), Jules (compose) | Une fois l'API vérifiée |

## Les conteneurs

- `api-bancaire-tls` (nginx) porte l'adresse 10.10.20.20, pose les routes vers `fw-banque` comme le fait le bloc
  nginx actuel, termine le TLS sur 443 et relaie vers l'API. Il n'accepte que 10.10.30.10.
- `api-bancaire` (ASP.NET Core) partage son espace réseau (`network_mode: service:…`) et n'écoute que sur
  `127.0.0.1:8080` : rien en clair sur le réseau. Il tourne sans root, sans aucune capacité, en lecture seule.
  Il garde le nom `api-bancaire` : les droits sudo de felix restent valables.
- `api-bancaire-migrations` se lance à la demande, met la base à jour et s'arrête. Il sort lui aussi en
  10.10.20.20, donc par le flux 4 vers 10.10.40.10:5432.

Si `api-bancaire-tls` redémarre, il faut relancer `api-bancaire` ensuite (son réseau disparaît avec lui).

L'adresse du poste arrive jusqu'à l'API : le back-office la met dans `X-Forwarded-For`, nginx y ajoute
10.10.30.10, et l'API lit ces deux sauts (loopback et `Reseau__ProxysDeConfiance__0=10.10.30.10`). Le quota anti
force brute se compte ainsi par poste, et le journal d'audit note le bon poste.

## Trois rôles PostgreSQL

- `starbank_proprietaire` possède la base et les tables. Il ne sert qu'aux migrations. Pas superutilisateur.
- `starbank_api` est le rôle de l'API. Il lit et écrit les données, mais ne possède aucune table : il ne peut
  donc pas retirer les déclencheurs qui rendent le journal d'audit en ajout seul (refus de `UPDATE`, `DELETE` et
  `TRUNCATE` sur `JournauxAudit`).
- `starbank_sauvegarde` lit seulement, pour le `pg_dump` du serveur de sauvegarde (flux 9). Sans mot de passe
  tant que ce serveur n'existe pas.

`bank_admin` reste le superutilisateur de `db-core` ; StarBank ne l'utilise jamais.

## 1. Réseau et volume (Jules, avant tout le reste)

### db-core : route de retour et volume nommé

Constat : depuis `api-bancaire`, `nc -zv 10.10.40.10 5432` expire, alors que les routes de `api-bancaire` et la
règle `10.10.20.20 → 10.10.40.10:5432` de `fw-banque` sont en place. Cause vérifiée le 22/12/2026 : `ip route`
dans `db-core` ne montre que 10.10.40.0/24. `data-net` étant `internal`, il n'y a pas non plus de route par défaut :
la réponse vers 10.10.20.20 ne part pas. `br_netfilter` n'est pas chargé sur le VPS, donc l'isolation de Docker ne
filtre pas le trafic qui passe par `fw-banque` : ajouter la route doit suffire.

De plus, les données de `db-core` sont dans un volume **anonyme** : un `docker compose down` suivi d'un `up`
repart d'une base vide. La base est vide aujourd'hui, c'est le moment de passer à un volume nommé.

Bloc proposé (ajouts : `cap_add`, `entrypoint`, `volumes`) :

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
    volumes:
      - db-core-data:/var/lib/postgresql/data
    networks:
      data-net:
        ipv4_address: 10.10.40.10

# en bas du fichier, au premier niveau
volumes:
  db-core-data:
```

Puis `sudo docker compose up -d db-core`, et vérifier depuis l'`api-bancaire` actuel :
`sudo docker exec api-bancaire nc -zv -w 3 10.10.40.10 5432` doit répondre `open`. Au premier démarrage, PostgreSQL recrée `bank_admin` et la base
`starbank` à partir de `core.env`. Des rôles créés avant ce changement sont à recréer (étape 2).

PostgreSQL lui-même tourne ensuite sous l'utilisateur `postgres`, sans cette capacité. Autre solution, sans
toucher `db-core` : une ligne dans `fw-banque`,
`iptables -t nat -A POSTROUTING -s 10.10.20.20 -d 10.10.40.10 -p tcp --dport 5432 -j MASQUERADE` ; mais la base
voit alors toutes les connexions venir de 10.10.40.254, et ne peut plus filtrer par adresse.

`db-portail` (10.10.40.20) a le même besoin, pour 10.10.60.0/24 (flux 6) et pour 10.10.20.0/24 (flux 5), et sans
doute le même volume anonyme.

### intranet-rh : route vers l'API

(Déjà comprise dans `compose.intranet-rh.yml` : à ajouter seulement pour vérifier l'API avant la partie 6.)

`fw-banque` autorise 10.10.30.10 → 10.10.20.20:443, mais `intranet-rh` n'a aucune route vers 10.10.20.0/24
(vérifié avec `ip route`), contrairement aux postes. Sans elle, le back-office ne joindra pas l'API. À ajouter à son bloc :

```yaml
    cap_add:
      - NET_ADMIN
    command: >
      sh -c "ip route replace 10.10.20.0/24 via 10.10.30.254 &&
      exec nginx -g 'daemon off;'"
```

## 2. Rôles PostgreSQL (felix, une fois l'étape 1 faite)

```sh
curl -fsSL -o /tmp/db-core-roles.sql \
  https://raw.githubusercontent.com/VISCHENZISCH/starbank-core-api/main/deploy/starlab/db-core-roles.sql
sudo docker cp /tmp/db-core-roles.sql db-core:/tmp/db-core-roles.sql
sudo docker exec db-core sh -c 'psql -U "$POSTGRES_USER" -d starbank -v ON_ERROR_STOP=1 -f /tmp/db-core-roles.sql && rm /tmp/db-core-roles.sql'
rm /tmp/db-core-roles.sql
```

(`docker cp` puis `docker exec db-core …` : ce sont les formes que les droits sudo de felix autorisent ;
`docker exec -i db-core` ne l'est pas.)

Puis les mots de passe, saisis au clavier (ni dans l'historique du shell, ni dans la liste des processus) :

```sh
openssl rand -hex 24      # deux fois : un mot de passe par rôle, à garder pour l'étape 3
sudo docker exec -it db-core sh -c 'psql -U "$POSTGRES_USER" -d starbank'
#   \password starbank_proprietaire
#   \password starbank_api
#   \q
```

`-hex` plutôt que `-base64` : pas de `=`, `+` ni `/` dans la chaîne de connexion.

## 3. Fichiers sur le VPS (felix)

Tout dans `/opt/starlab/db/starbank/`, sous `/opt/starlab/db/` (à felix, mode 700, à côté de `core.env`) :

```sh
mkdir -p /opt/starlab/db/starbank && cd /opt/starlab/db/starbank
umask 077
depot=https://raw.githubusercontent.com/VISCHENZISCH/starbank-core-api/main/deploy/starlab

# Config nginx et certificat
curl -fsSL -o nginx-api-bancaire.conf "$depot/nginx-api-bancaire.conf"
curl -fsSL -o /tmp/creer-certificat.sh "$depot/creer-certificat.sh"
sh /tmp/creer-certificat.sh /opt/starlab/db/starbank && rm /tmp/creer-certificat.sh

# Variables
nano migrations.env        # modèle : migrations.env.exemple
nano api-bancaire.env      # modèle : api-bancaire.env.exemple
nano mailpit.env           # modèle : mailpit.env.exemple
```

Résultat :

```
/opt/starlab/db/starbank/
├── api-bancaire.env          secrets de l'API
├── migrations.env            connexion du rôle propriétaire
├── mailpit.env               compte de la boîte de test
├── nginx-api-bancaire.conf
├── ca/ca.key, ca/ca.crt      autorité interne : jamais montée dans un conteneur
└── tls/api-bancaire.crt, .key   montés dans api-bancaire-tls
```

Les quatre clés de `api-bancaire.env` se génèrent chacune avec `openssl rand -base64 32`. Elles ne vont ni dans
Git ni dans la base, et doivent être sauvegardées à part, avec `ca/ca.key` : en changer une a des effets (voir
les commentaires du modèle). Le certificat serveur vaut 825 jours, l'autorité 5 ans.

## 4. Compose et premier lancement (Jules)

Remplacer le bloc `api-bancaire:` de `/opt/starlab/docker-compose.yml` par les quatre services de
`compose.api-bancaire.yml`, et mettre l'ancre `x-starbank-api` en haut du fichier. Puis, avec `sudo` (Compose lit
les fichiers de `/opt/starlab/db/`, fermé à tous sauf felix et root) :

```sh
cd /opt/starlab
sudo docker compose rm -sf api-bancaire                # retire l'ancien nginx, qui tient encore 10.10.20.20
sudo docker compose up -d api-bancaire-tls mailpit
sudo docker compose run --rm api-bancaire-migrations
sudo docker compose up -d --build api-bancaire
```

Avec la v2, les flux `10.10.10.10 → 10.10.20.20:80` et `10.10.30.0/24 → 10.10.20.20:80` de `fw-banque` ne
servent plus : seul `10.10.30.10 → 10.10.20.20:443` reste.

## 5. Vérifier (felix)

```sh
sudo docker logs --tail 20 api-bancaire-tls    # aucune ligne [emerg]
sudo docker logs --tail 30 api-bancaire        # doit finir par « Now listening on: http://127.0.0.1:8080 »

# Depuis le back-office, par le flux 3, en vérifiant le certificat avec l'autorité interne
sudo docker cp /opt/starlab/db/starbank/ca/ca.crt intranet-rh:/tmp/starlab-ca.crt
sudo docker exec intranet-rh curl -sS --cacert /tmp/starlab-ca.crt https://10.10.20.20/health

# Horloge du VPS : les conteneurs utilisent la sienne
timedatectl    # attendu : « System clock synchronized: yes » et « NTP service: active »
```

L'horloge compte : un code à 6 chiffres change toutes les 30 secondes, et le journal d'audit est daté par l'API. Si elle
n'est pas synchronisée, Jules l'active avec `sudo timedatectl set-ntp true`, puis on relance `timedatectl`. Le fuseau du
VPS n'a pas d'importance : l'API enregistre en UTC et les écrans affichent l'heure du Bénin (UTC+1).

La commande `curl` doit répondre `Healthy`. Attention : `/health` ne teste pas la base. Si `intranet-rh` n'a pas `curl`, la variante
`sudo docker exec intranet-rh wget -qO- --no-check-certificate https://10.10.20.20/health` prouve le chemin
réseau, mais pas le certificat.

## 6. Back-office (intranet-rh)

`intranet-rh` (nginx) garde son nom et son adresse 10.10.30.10, pose la route vers l'API et termine le TLS.
`intranet-rh-app` (ASP.NET Core) partage son réseau et n'écoute que sur `127.0.0.1:8080`. Il n'a pas de base :
il parle à l'API avec le jeton de l'employé connecté. `redis` est son cache, sur le même réseau et en loopback lui aussi. Son volume garde les clés des cookies et les journaux.

### Fichiers (felix)

```sh
depot=https://raw.githubusercontent.com/VISCHENZISCH/starbank-core-api/main/deploy/starlab
curl -fsSL -o /tmp/certificat-bo.sh "$depot/creer-certificat-intranet-rh.sh"
sh /tmp/certificat-bo.sh /opt/starlab/db/starbank && rm /tmp/certificat-bo.sh
curl -fsSL -o /opt/starlab/db/starbank/back-office/nginx-intranet-rh.conf "$depot/nginx-intranet-rh.conf"
(umask 077; echo "Redis__MotDePasse=$(openssl rand -hex 32)" > /opt/starlab/db/starbank/back-office/redis.env)
```

### Lancement (Jules)

Remplacer le bloc `intranet-rh:` par les trois services de `compose.intranet-rh.yml`, ajouter le volume
`intranet-rh-donnees` aux volumes du bas du fichier, et mettre le commit à déployer à la place de
`COMMIT_A_DEPLOYER`. Puis :

```sh
cd /opt/starlab
sudo docker compose up -d --build intranet-rh redis intranet-rh-app
```

### Vérifier (felix)

```sh
sudo docker logs --tail 30 intranet-rh-app
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/api
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/redis
```

La dernière commande vérifie Redis (voir `REDIS.md`). Celle de `/health/api` doit répondre `Healthy` : route, pare-feu, certificat, nginx et API sont bons. Sinon, le journal
donne la cause :

| Dans le journal | À vérifier |
|---|---|
| `Liaison avec l'API Core établie` | Rien : tout va bien |
| `aucune réponse dans le délai` ou `connexion impossible` | `ip route` dans `intranet-rh`, règle 10.10.30.10 → 10.10.20.20:443 de `fw-banque`, `api-bancaire-tls` lancé |
| `certificat TLS refusé` | `back-office/ca.crt` est bien la copie de `ca/ca.crt` ; date d'expiration du certificat de l'API |
| `403 : le nginx de l'API refuse l'adresse` | Le back-office ne sort pas en 10.10.30.10 (NAT, mauvais réseau) |
| `502 : nginx répond, mais l'API derrière lui est arrêtée` | `docker logs api-bancaire` |

Le back-office refuse de démarrer si `ApiCore__BaseUrl` n'est pas en `https` ou si des données factices sont activées.
Les postes doivent reconnaître `ca/ca.crt` pour ouvrir https://10.10.30.10/ sans avertissement.

**Administrateur initial** : une fois connecté au back-office avec `admin` et le mot de passe provisoire
(changement imposé à la première connexion), felix retire les deux lignes `Amorcage__…` de `api-bancaire.env`, puis
Jules lance `sudo docker compose up -d api-bancaire`. Un simple `docker restart` ne relit pas ce fichier.

## 7. Lire les e-mails de test

L'API note chaque e-mail dans la base avec l'opération, l'envoie dans les secondes qui suivent et réessaie jusqu'à 8 fois
en 22 heures. Une panne d'e-mail ne bloque donc aucune opération. Au lab, tout arrive dans Mailpit, qui n'envoie rien
dehors. Sa page n'est publiée nulle part : elle se lit par un tunnel ouvert depuis son poste, avec la connexion SSH ou
Teleport habituelle.

```sh
ssh -N -L 8025:10.10.20.30:8025 <connexion habituelle au VPS>
```

Puis ouvrir http://localhost:8025 avec le compte de `mailpit.env`. Si rien n'arrive :

```sh
sudo docker logs --tail 50 api-bancaire | grep -i e-mail    # la cause, sans adresse ni code
```

Mailpit garde les 500 derniers e-mails, en mémoire : un redémarrage les efface. Ils contiennent des codes d'activation,
donc le compte ne se partage pas.

## Mettre à jour (Jules)

Changer le commit dans `x-starbank-api` (`#<nouveau sha>`), puis :

```sh
sudo docker compose build api-bancaire api-bancaire-migrations
sudo docker compose run --rm api-bancaire-migrations
sudo docker compose up -d api-bancaire
```

**Première version avec les e-mails** : avant ces commandes, felix ajoute les lignes `Courriel__…` à `api-bancaire.env`
et crée `mailpit.env` ; Jules ajoute le service `mailpit` au compose et lance `sudo docker compose up -d mailpit`. Sans
les lignes `Courriel__…`, l'API refuse de démarrer.

**Première version avec les liens de mot de passe** : felix ajoute aussi `BackOffice__Adresse` à `api-bancaire.env`
(adresse du back-office telle que les employés l'ouvrent, en https). Sans elle, l'API refuse de démarrer. L'API et le
back-office se mettent à jour ensemble.

Revenir en arrière : remettre l'ancien commit et relancer les deux dernières commandes. Les migrations ne
s'annulent pas toutes seules ; une version plus ancienne fonctionne tant qu'aucune migration n'a supprimé de
colonne dont elle a besoin.

## Points d'attention

1. **Ne pas exposer l'API sur Internet.** Le bloc `location /api/` commenté dans la config nginx du site public
   (`starbank-web/deploy/nginx/starbank.conf`) enverrait `/api/` du site vers `api-bancaire` : la connexion des
   employés, l'administration et l'export du journal d'audit deviendraient accessibles depuis Internet. Il ne
   faut pas l'activer : la topologie v2 n'a aucun flux de la DMZ vers le Core.
2. **CoreSync (flux 5) est facultatif.** Sans `ConnectionStrings__Portail` ni `Portail__CleCodes`, l'API marche sans espace
   client. Avec les deux, elle met à jour `db-portail` toutes les 10 secondes. Si `db-portail` s'arrête, l'API continue et
   réessaie chaque minute. Mise en place : `PORTAIL.md`.
3. **Journaux (flux 8).** L'API écrit ses journaux sur la sortie standard. L'envoi vers `logs` (10.10.50.30:514)
   se fera plutôt par le pilote de journaux de Docker (`logging: driver: syslog`), une fois MGMT en place.

Le back-office se met à jour à part (commit dans le bloc `intranet-rh-app`). Quand le contrat entre les deux change,
mettre l'API à jour d'abord :

```sh
sudo docker compose up -d --build intranet-rh-app
```
