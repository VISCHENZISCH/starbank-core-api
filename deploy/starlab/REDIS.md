# Ajouter Redis au back-office StarBank

Pour Jules et felix. Le back-office (`intranet-rh`) range maintenant son cache dans Redis. Il faut ajouter **un conteneur**
et mettre le back-office à jour. L'API, la base et `fw-banque` ne changent pas.

## En bref

| | |
|---|---|
| Image | `redis:8.2.13-alpine` (30 Mo à télécharger) |
| Réseau | Celui de `intranet-rh`, en `127.0.0.1:6379` seulement |
| Adresse IP, port publié, règle de pare-feu | Aucun |
| Volume, sauvegarde | Aucun : tout expire en 8 heures au plus |
| Mémoire | 128 Mo de données, 256 Mo au maximum pour le conteneur |
| Secret | Un mot de passe, dans `/opt/starlab/db/starbank/back-office/redis.env` |

Redis contient les connexions en cours, les essais de mot de passe manqués, les photos des employés et la date des derniers
chiffres du tableau de bord. Les jetons et les photos y sont **chiffrés** par le back-office, avec des clés qui ne sont pas dans Redis.

**Si Redis s'arrête**, le back-office continue avec sa propre mémoire. Un employé en train de se connecter peut devoir
recommencer ; les sessions déjà ouvertes restent ouvertes.

## 1. Créer le mot de passe (felix)

À faire **avant** l'étape 2 : les deux conteneurs lisent ce fichier et ne démarrent pas sans lui.

```sh
(umask 077; echo "Redis__MotDePasse=$(openssl rand -hex 32)" > /opt/starlab/db/starbank/back-office/redis.env)
ls -l /opt/starlab/db/starbank/back-office/redis.env    # attendu : -rw-------
```

Le fichier ne va ni dans Git, ni dans un message.

## 2. Modifier le compose (Jules)

Dans `/opt/starlab/docker-compose.yml`, d'après `compose.intranet-rh.yml` de ce dossier :

1. Copier le service `redis` en entier, tel quel.
2. Dans `intranet-rh-app`, faire quatre changements :

```yaml
    build:
      context: https://github.com/VISCHENZISCH/starbank-core-api.git#COMMIT_A_DEPLOYER   # sha donné par felix
    env_file: ./db/starbank/back-office/redis.env     # ajouté
    environment:
      Redis__Adresse: 127.0.0.1:6379                  # ajouté ; garder les autres lignes
    depends_on: [intranet-rh, redis]                  # redis ajouté
```

Les `$$` du service `redis` sont voulus : Compose les transforme en un seul `$`.

## 3. Lancer (Jules)

```sh
cd /opt/starlab
sudo docker compose config --quiet && echo "compose correct"
sudo docker compose up -d redis
sudo docker compose up -d --build intranet-rh-app
```

Le back-office est coupé quelques secondes. Les employés connectés le restent.

## 4. Vérifier

```sh
sudo docker ps --filter name=redis                                               # Jules : « healthy » après 30 s
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/redis        # felix : « Healthy »
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/api          # felix : « Healthy »
```

Ensuite, se connecter une fois au back-office, puis relire son journal :

```sh
sudo docker logs --tail 50 intranet-rh-app | grep "Cache"    # attendu : « Cache : Redis répond. »
```

## En cas de problème

| Ce qu'on voit | Quoi faire |
|---|---|
| `env file … redis.env not found` | Faire l'étape 1 |
| Le back-office s'arrête avec `Redis:MotDePasse est obligatoire` | `env_file` manque dans `intranet-rh-app`, ou le fichier est vide |
| Le back-office s'arrête avec `Redis:Adresse doit être locale` | Remettre `127.0.0.1:6379` |
| `Cache : Redis ne répond pas` ou `/health/redis` répond 503 | `sudo docker logs redis`, puis `sudo docker compose up -d redis` |
| Même erreur alors que Redis tourne | Le mot de passe a changé : `sudo docker compose up -d --force-recreate redis intranet-rh-app` |
| Plus rien ne répond après un redémarrage de `intranet-rh` | Redis et le back-office partagent son réseau : `sudo docker compose up -d --force-recreate redis intranet-rh-app` |

## Revenir en arrière

Retirer la ligne `Redis__Adresse`, puis :

```sh
sudo docker compose up -d intranet-rh-app
sudo docker compose rm -sf redis
```

Le back-office reprend son cache en mémoire. Aucune donnée n'est perdue.
