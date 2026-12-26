# Mettre l'espace client en ligne

Salut Jules ! Ici, on installe l'espace client : le serveur du portail (`svc-portail`), sa base (`db-portail`) et le lien avec le
site. **À faire seulement quand tout [POUR-JULES.md](POUR-JULES.md) est fini et vérifié.** Suis les blocs dans l'ordre. Si un bloc
ne donne pas le résultat attendu, arrête-toi là et écris-moi.

Rien ne change pour les employés tant que le bloc 5 n'est pas fait. Le site garde sa page « Service non disponible » jusqu'au bloc 6.

| Bloc | Qui |
|---|---|
| 1. Base `db-portail` | Jules |
| 2. Rôles et fichiers | felix |
| 3. Compose et tables | Jules |
| 4. Vérifier le portail | Jules |
| 5. Relier l'API | felix, puis Jules |
| 6. Relier le site | Jules |

**Règles de `fw-banque` nécessaires**, déjà présentes dans ton compose du 22 décembre. Vérifie juste qu'elles y sont encore :

- `10.10.10.10 → 10.10.60.10:8443` (le site vers le portail)
- `10.10.60.10 → 10.10.40.20:5432` (le portail vers sa base)
- `10.10.20.20 → 10.10.40.20:5432` (l'API vers la base du portail)

Il ne faut **aucune** règle de `10.10.60.10` vers `10.10.20.20` : le portail ne doit jamais joindre l'API.

## 1. Préparer `db-portail` (Jules)

**Pourquoi :** ses données sont sans doute dans un volume anonyme, et elle n'a pas de route pour répondre.

Vérifie d'abord qu'elle est vide :

```sh
sudo docker exec db-portail sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "\dt *.*" | grep -v "pg_catalog\|information_schema"'
```

**Attendu :** aucune table. S'il y en a, arrête-toi et écris-moi : le changement de volume les ferait disparaître.

Garde une copie du compose, puis remplace le bloc `db-portail` par celui de [compose.svc-portail.yml](compose.svc-portail.yml), et
ajoute les volumes `db-portail-data` et `svc-portail-donnees` en bas du fichier.

```sh
cd /opt/starlab
sudo cp -p docker-compose.yml docker-compose.yml.avant-portail
sudo docker compose up -d db-portail
sudo docker exec db-portail ip route
```

**Attendu :** deux lignes `via 10.10.40.254`, pour `10.10.20.0/24` et `10.10.60.0/24`.

## 2. Rôles et fichiers (felix)

Les rôles, dans une base neuve. Si `sudo` refuse ces commandes sur `db-portail`, Jules les lance :

```sh
depot=https://raw.githubusercontent.com/VISCHENZISCH/starbank-core-api/main/deploy/starlab
curl -fsSL -o /tmp/db-portail-roles.sql "$depot/db-portail-roles.sql"
sudo docker cp /tmp/db-portail-roles.sql db-portail:/tmp/db-portail-roles.sql
sudo docker exec db-portail sh -c 'createdb -U "$POSTGRES_USER" starbank_portail'
sudo docker exec db-portail sh -c 'psql -U "$POSTGRES_USER" -d starbank_portail -v ON_ERROR_STOP=1 --single-transaction -f /tmp/db-portail-roles.sql'
```

Les mots de passe, saisis au clavier (un `openssl rand -hex 24` par rôle) :

```sh
sudo docker exec -it db-portail sh -c 'psql -U "$POSTGRES_USER" -d starbank_portail'
#   \password portail_proprietaire
#   \password portail_app
#   \password portail_core_sync
#   \q
```

Puis les fichiers :

```sh
curl -fsSL -o /tmp/certificat-portail.sh "$depot/creer-certificat-svc-portail.sh"
sh /tmp/certificat-portail.sh /opt/starlab/db/starbank && rm /tmp/certificat-portail.sh
cd /opt/starlab/db/starbank/portail
curl -fsSL -o nginx-svc-portail.conf "$depot/nginx-svc-portail.conf"
umask 077
nano portail.env       # modèle : portail.env.exemple
nano migrations.env    # modèle : portail-migrations.env.exemple
```

Garder `portail.env` à part, avec les autres clés.

## 3. Compose et tables (Jules)

Remplace le bloc `svc-portail` par les trois services `svc-portail`, `svc-portail-migrations` et `svc-portail-app` de
[compose.svc-portail.yml](compose.svc-portail.yml). Mets l'ancre `x-starbank-portail` en haut du fichier, avec la version que je te donne
à la place de `COMMIT_A_DEPLOYER`.

```sh
cd /opt/starlab
sudo docker compose config --quiet && echo "compose correct"
sudo docker compose up -d svc-portail
sudo docker compose build svc-portail-migrations svc-portail-app
sudo docker compose run --rm svc-portail-migrations
sudo docker compose up -d svc-portail-app
```

**Attendu :** la quatrième commande finit par `Done.`. Si elle échoue, ne lance pas la dernière.

## 4. Vérifier le portail (Jules)

```sh
sudo docker logs --tail 20 svc-portail-app
sudo docker exec svc-portail wget -qO- http://127.0.0.1:8080/health
```

**Attendu :** `Now listening on: http://127.0.0.1:8080`, puis `Healthy`.

## 5. Relier l'API (felix, puis Jules)

felix ajoute à `api-bancaire.env` les deux lignes `ConnectionStrings__Portail` et `Portail__CleCodes` (modèle :
`api-bancaire.env.exemple`). Les deux vont ensemble : avec une seule, l'API refuse de démarrer. Puis Jules :

```sh
cd /opt/starlab
sudo docker compose up -d api-bancaire
sleep 30; sudo docker logs --since 1m api-bancaire 2>&1 | grep -i "espace client"
sudo docker exec db-portail sh -c 'psql -U "$POSTGRES_USER" -d starbank_portail -c "select * from projection.\"Releve\""'
```

**Attendu :** la deuxième commande n'affiche rien. La troisième affiche une ligne avec l'heure actuelle (en UTC), qui avance toutes les
10 secondes.

## 6. Relier le site (Jules)

**Le site doit d'abord être en HTTPS.** Sans HTTPS, le navigateur refuse le cookie de connexion : personne ne pourrait entrer.

Dans `server-web`, il faut `NET_ADMIN`, la route `ip route replace 10.10.60.0/24 via 10.10.10.254` au démarrage (comme pour
`svc-portail`), et ce montage :

```yaml
      - ./db/starbank/portail/ca.crt:/etc/nginx/starlab-ca.crt:ro
```

Puis ce bloc dans la configuration nginx du site, dans le `server` en HTTPS :

```nginx
    location /bff/ {
        proxy_pass https://10.10.60.10:8443;
        proxy_ssl_verify on;
        proxy_ssl_trusted_certificate /etc/nginx/starlab-ca.crt;
        proxy_ssl_name svc-portail;    # nginx vérifie un nom, pas une adresse IP   
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $remote_addr;    # remplace ce que le navigateur aurait écrit
        proxy_set_header X-Forwarded-Proto $scheme;
        client_max_body_size 16k;
    }
```

N'ajoute jamais de bloc vers `10.10.20.20` : l'API ne doit pas être joignable depuis Internet.

**L'adresse des visiteurs.** Aujourd'hui, `fw-banque` cache l'adresse des visiteurs (`MASQUERADE` vers `10.10.10.10`) : le site les voit
tous venir de `10.10.10.254`. Le portail accepte 10 essais de connexion par minute et 10 demandes de compte par heure, **par
adresse** : une seule personne pourrait donc bloquer tout le monde. Pour le port 443, n'ajoute pas ce `MASQUERADE`. Donne plutôt à `server-web` une route de retour :
`ip route replace default via 10.10.10.254`.

```sh
sudo docker logs --tail 5 server-web    # après une visite depuis un téléphone en 4G
```

**Attendu :** l'adresse publique du téléphone, pas `10.10.10.254`.

Envoie-moi le résultat. Je teste ensuite une demande de compte, l'activation et la connexion.

## Si ça se passe mal

| Ce que tu vois | Quoi faire |
|---|---|
| `Failed to connect to 10.10.40.20:5432` | Les routes du bloc 1, ou les règles de `fw-banque` |
| `permission denied for schema` | Le script des rôles n'a pas été lancé avant les tables : écris-moi |
| Le portail s'arrête et parle de `Portail:` | Il manque une ligne dans mon `portail.env` : écris-moi |
| L'API répète « Espace client … impossible » | Le reste de l'API marche. Envoie-moi `sudo docker logs --tail 50 api-bancaire` |
| `502` sur `/bff/` | `sudo docker logs server-web` : certificat, route ou règle du pare-feu |
| Plus rien après un redémarrage de `svc-portail` | `sudo docker compose up -d --force-recreate svc-portail-app` |

**Pour revenir en arrière :** retire le bloc `location /bff/` du site, qui reprend sa page « Service non disponible ». Côté API, je retire
les deux lignes du bloc 5 et tu relances `sudo docker compose up -d api-bancaire`. Les comptes et les opérations ne sont pas touchés :
`db-portail` n'en contient qu'une copie.

## À sauvegarder ensuite

- Le volume `svc-portail-donnees` : ses clés chiffrent la double authentification. Sans elles, chaque client doit se réactiver.
- La base `starbank_portail` : mots de passe des clients. Le rôle `portail_sauvegarde` est prêt, sans mot de passe pour l'instant.
