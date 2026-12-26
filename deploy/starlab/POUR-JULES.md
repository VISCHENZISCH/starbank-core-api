# Pour Jules : mise à jour de StarBank

Salut Jules ! Le code est prêt et testé. Il reste à l'installer sur le serveur, et le point délicat, c'est la migration de
la base (bloc 4). Suis les blocs **dans l'ordre**. Si un bloc ne donne pas le résultat attendu, arrête-toi là et écris-moi.

**Version à installer**, la même pour l'API et le back-office :

```
5b4a9ff02e0137a43657fe56a036ab22cd21d043
```

**Ce qui change :** l'API et le back-office sont mis à jour, et il y a deux petits conteneurs en plus, `mailpit` et `redis`.
Rien à ouvrir dans `fw-banque`. Prévois une petite coupure pendant les blocs 4 et 5.

## 0. Avant de commencer

J'ai besoin de deux réponses :

- L'adresse `10.10.20.30` est-elle libre ? Je la voudrais pour `mailpit`.
- Quelle adresse exacte les employés tapent-ils pour ouvrir le back-office par Teleport ?

De mon côté, je prépare `api-bancaire.env`, `mailpit.env` et `redis.env`. **Attends mon « c'est prêt »** : sans ces
fichiers, rien ne démarre.

## 1. Sauvegarder la base

**Pourquoi :** la mise à jour modifie la base. Il faut pouvoir revenir en arrière.

```sh
sudo sh -c 'umask 077; docker exec db-core sh -c "pg_dump -U \$POSTGRES_USER -d starbank -Fc" > /root/starbank-avant-maj.dump'
sudo sh -c 'docker exec -i db-core pg_restore -l < /root/starbank-avant-maj.dump | head -5'
```

**Attendu :** la deuxième commande affiche le début du sommaire de la sauvegarde. Si elle affiche une erreur, ne continue pas.

Vérifie aussi que les données de `db-core` sont dans un volume **nommé** :

```sh
sudo docker inspect db-core --format '{{range .Mounts}}{{.Name}} -> {{.Destination}}{{println}}{{end}}'
```

**Attendu :** un nom lisible, comme `starlab_db-core-data`. Si c'est une longue suite de lettres et de chiffres, dis-le-moi
et ne recrée surtout pas `db-core`.

## 2. Modifier le compose

**Pourquoi :** installer la nouvelle version et déclarer les deux nouveaux conteneurs.

Garde d'abord une copie, elle contient aussi les anciens numéros de version :

```sh
cd /opt/starlab
sudo cp -p docker-compose.yml docker-compose.yml.avant-maj
```

Puis, dans `docker-compose.yml` :

1. **API :** dans `x-starbank-api`, remplace ce qui suit le `#` par la nouvelle version.
2. **Back-office :** dans `intranet-rh-app`, fais pareil, avec la même version.
3. **Mailpit :** copie le service `mailpit` de [compose.api-bancaire.yml](compose.api-bancaire.yml), tel quel.
4. **Redis :** copie le service `redis` de [compose.intranet-rh.yml](compose.intranet-rh.yml), tel quel (les `$$` sont voulus).
5. Toujours dans `intranet-rh-app`, ajoute ceci sans toucher aux autres lignes :

```yaml
    env_file: ./db/starbank/back-office/redis.env
    environment:
      Redis__Adresse: 127.0.0.1:6379
    depends_on: [intranet-rh, redis]
```

```sh
sudo docker compose config --quiet && echo "compose correct"
```

**Attendu :** `compose correct`.

## 3. Lancer Mailpit

**Pourquoi :** c'est la boîte de test des e-mails. Elle reçoit tout et n'envoie rien dehors.

```sh
sudo docker compose up -d mailpit
sudo docker ps --filter name=mailpit
```

**Attendu :** `mailpit` est en marche (`Up`).

## 4. Migrer la base et mettre l'API à jour

**Pourquoi :** la nouvelle API a besoin de nouvelles tables et colonnes. La migration les ajoute **avant** qu'elle démarre.

**Pas de sauvegarde vérifiée au bloc 1, pas de migration.**

Construis d'abord, sans rien couper :

```sh
sudo docker compose build api-bancaire api-bancaire-migrations
```

Puis lance la migration :

```sh
sudo docker compose run --rm api-bancaire-migrations
```

**Attendu :** six migrations s'appliquent (`Avatars`, `Courriels`, `LienMotDePasse`, `ControleInterne`, `ClotureParComptable`,
`CoreSync`), puis `Done.`. Si tu vois une erreur, **ne lance pas la suite** : l'ancienne API continue de tourner. Copie-moi le message.

Quand tu as `Done.`, démarre la nouvelle API :

```sh
sudo docker compose up -d api-bancaire
sudo docker logs --tail 30 api-bancaire
```

**Attendu :** le journal contient `Now listening on: http://127.0.0.1:8080`.

## 5. Lancer Redis et mettre le back-office à jour

**Pourquoi :** Redis garde le cache du back-office. Fais ce bloc juste après le 4 : les deux versions vont ensemble.

```sh
sudo docker compose up -d redis
sudo docker compose up -d --build intranet-rh-app
```

## 6. Vérifier

```sh
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/api
sudo docker exec intranet-rh wget -qO- http://127.0.0.1:8080/health/redis
```

**Attendu :** `Healthy` deux fois. Envoie-moi le résultat, je teste ensuite la connexion et les e-mails.

## Si ça se passe mal

| Ce que tu vois | Quoi faire |
|---|---|
| La migration affiche une erreur | Ne la relance pas, ne démarre pas la nouvelle API : envoie-moi le message |
| `env file … not found` | Il manque un de mes fichiers : écris-moi |
| L'API s'arrête et parle de `Courriel` ou de `BackOffice` | Il manque une ligne dans mon `api-bancaire.env` : écris-moi |
| `/health/redis` ne répond pas `Healthy` | `sudo docker logs redis`. Le back-office marche quand même, sans Redis |
| Plus rien ne répond après un redémarrage de `intranet-rh` | `sudo docker compose up -d --force-recreate redis intranet-rh-app` |

**Pour revenir en arrière**, remets l'ancien compose et reconstruis :

```sh
cd /opt/starlab
sudo cp -p docker-compose.yml.avant-maj docker-compose.yml
sudo docker compose up -d --build api-bancaire intranet-rh-app
```

Ne touche pas à la base : l'ancienne version sait travailler avec la nouvelle. La sauvegarde du bloc 1 ne sert que si des
données sont abîmées, et on la remet ensemble.

## Ensuite : l'espace client

Quand tout est vérifié et que le site est en HTTPS, la suite est dans [PORTAIL.md](PORTAIL.md) : le portail des clients et sa base,
avec la même version. Rien ne presse, le reste marche sans lui.

## Plus tard, sans urgence

- **Sauvegarde automatique :** une copie chiffrée de la base chaque nuit, gardée hors du VPS. C'est le plus important de cette liste.
- **Certificat :** un nom de domaine et Let's Encrypt, pour ne plus avoir d'alerte dans le navigateur.
- **Alertes :** un outil comme Uptime Kuma, qui prévient quand un service tombe.
- **Postes :** ouvrir le back-office depuis de vrais postes internes. Par Teleport, ils ont tous la même adresse.
- **Administration :** réserver l'accès administrateur dans Teleport.

Merci à toi !
