# Ferrox : fonctionnalités à développer

Ce fichier dit où placer Ferrox dans StarLab, ce qu'il fait déjà, ce qu'il faut lui ajouter, et comment l'ouvrir plus tard au grand public.

Basé sur la lecture du code de [Ferrox](https://github.com/VISCHENZISCH/Ferrox), commit `cc7d728`, le 26 décembre 2026. Les points marqués « corrigé » l'ont été le même jour, après ce commit. Tâche P2 du [suivi](SUIVI.md).

## En bref

- **Rôle dans StarLab :** la porte de sortie des postes de l'agence vers Internet. Il filtre, note et alerte.
- **Ce n'est pas** un proxy d'entrée : le site, le back-office et l'API gardent leur nginx.
- **Bonne nouvelle :** le moteur est très avancé. Tout ce que le cahier des charges prévoyait jusqu'à la 1.0 est codé, sauf ce qui avait été écarté (QUIC).
- **Avant StarLab, il manque 7 choses** (lot 1). Les plus importantes : tout bloquer sauf une liste et protéger la console. L'interdiction des adresses internes est faite.
- **Grand public :** même moteur, avec une installation simple et des réglages prêts à l'emploi (lot 4).
- **Pas urgent :** les postes de l'agence n'existent pas encore (tâche E4). Sans eux, Ferrox n'aurait rien à surveiller.

## 1. Sa place dans StarLab

```mermaid
flowchart LR
    P["Postes de l'agence<br/>10.10.30.21 et .22"]
    B["Back-office<br/>10.10.30.10"]
    F["Ferrox<br/>proxy et DNS"]
    FW{{"fw-banque"}}
    I([Internet])
    J["Journaux centraux"]

    P -->|"direct, sans Ferrox"| B
    P -->|"proxy et DNS"| F
    F -->|"seul autorisé à sortir"| FW --> I
    P -.->|"sortie directe : bloquée"| FW
    F -->|"événements, alertes"| J
```

| Trafic | Passe par Ferrox ? | Pourquoi |
|---|---|---|
| Poste vers Internet | **Oui** | C'est son rôle |
| Poste vers le back-office | Non | L'API verrait l'adresse de Ferrox, plus celle du poste : journal d'audit et limite d'essais faussés |
| Back-office vers l'API, API vers les bases | Non | Flux internes fixes, déjà limités par `fw-banque` |
| Internet vers le site et l'espace client | Non | C'est le travail de nginx. Ferrox n'est pas fait pour recevoir des visiteurs |
| Serveurs vers Internet (mises à jour) | Plus tard | Possible avec une liste très courte par serveur |
| Employés par Teleport | Non | Ils utilisent leur propre ordinateur, qui n'est pas dans StarLab |

### Où l'installer

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Une petite zone à part (conseillé)** | `fw-banque` contrôle les deux côtés. Si Ferrox est piraté, il n'est pas au milieu des postes | Un réseau et des règles à ajouter par Jules |
| B. Dans le LAN, à côté du back-office | Rapide, aucun nouveau réseau | Ferrox peut joindre directement les postes et le back-office |
| C. Sur chaque poste | Rien sur le serveur | Un employé peut l'arrêter, rien de central |

L'adresse et le nom de la zone sont à choisir avec Jules.

### Règles de `fw-banque` à prévoir

| De | Vers | Règle |
|---|---|---|
| Postes | Ferrox, port 3128 (proxy) et DNS | Autoriser |
| Postes | Internet, tous les ports | **Bloquer**, UDP 443 compris (QUIC) |
| Ferrox | Internet, 80 et 443 | Autoriser |
| Ferrox | Serveur DNS choisi | Autoriser |
| Ferrox | Toutes les zones internes | **Bloquer**, sauf les journaux centraux |
| Bastion | Console de Ferrox | Autoriser, lui seul |

**Sans la deuxième règle, Ferrox ne sert à rien :** il suffirait de retirer le proxy du navigateur pour lui échapper.

### Lire le contenu HTTPS : non dans StarLab

Ferrox sait déchiffrer le HTTPS (`[tls] mitm`), mais on le laisse éteint. Il verrait les mots de passe, et sa clé permettrait d'imiter n'importe quel site auprès des postes. Le nom du site, le volume et l'heure suffisent.

**Conséquence à accepter :** en HTTPS, on ne peut bloquer qu'un site entier, pas une page ni un type de fichier.

## 2. Ce que Ferrox fait déjà

| Domaine | Déjà dans le code |
|---|---|
| Proxy | HTTP et HTTPS, réglé dans le navigateur ou transparent ; fichier PAC de configuration automatique |
| DNS | Filtrage, cache, serveurs amont chiffrés (DoT, DoH) |
| Filtrage | Listes de sites dangereux mises à jour seules, catégories, sites ajoutés à la main, types de fichiers |
| Détection | Balises de logiciels espions, envois massifs de données, tunnels DNS, outils d'attaque, règles personnalisées en TOML |
| Accès | Réseaux autorisés, ports limités, un compte Basic, nombre de connexions plafonné |
| Journaux | Format ECS, envoi syslog, durée de conservation (30 jours), masquage des paramètres d'adresse |
| Suivi | Console web, historique SQLite, `/metrics` pour Prometheus, export CSV et JSON |
| Service | `ferroxd` avec unité systemd durcie, sans droits root |

**Attention :** le dépôt indique encore la version 0.2.0 et ne contient aucune étiquette. La documentation technique décrit aussi l'ancienne version : elle annonce comme manquants la purge des journaux, DoT, DoH et HTTP/2, qui sont faits.

### Faiblesses trouvées dans le code

| N° | Constat | Risque | Réglé par |
|---|---|---|---|
| 1 | Aucune adresse de destination n'est interdite. En HTTP simple, même le port n'est pas contrôlé | Un poste pourrait joindre une zone interne en passant par Ferrox | **Corrigé** (F2) |
| 2 | `config.toml` est créé sans droits restreints (lisible par tous sur ce PC), avec le mot de passe du proxy et le jeton en clair | Un autre compte de la machine peut les lire | **Corrigé** : droits `600`. Le mot de passe reste à hacher (F4) |
| 3 | La console renvoie ces mêmes secrets au navigateur, en HTTP, et marche sans jeton si on n'en met pas | Fuite des secrets, réglages modifiables par n'importe quel programme local | Secrets masqués : **corrigé**. Console sans jeton ni HTTPS : F5 |
| 4 | Le fichier PAC envoie aussi le back-office dans Ferrox | L'adresse du poste serait perdue dans l'audit | F3 |
| 5 | La liste « autorisé » passe avant les listes de sites dangereux | Un site autorisé puis piraté ne serait plus bloqué | F1 |
| 6 | Un tunnel n'est noté qu'à sa fermeture, et un client refusé n'est pas noté du tout | Une longue connexion reste invisible, une intrusion aussi | F7, F10 |

## 3. Lot 0 : mettre le dépôt en ordre

À faire en premier : on n'installe pas une version sans numéro.

- [ ] Compléter le CHANGELOG avec tout ce qui a été ajouté depuis la 0.2
- [ ] Corriger la partie « Limites actuelles » de la documentation, et la feuille de route de la page « À propos »
- [ ] Mesurer ce que le cahier des charges exige : 7 jours sans fuite de mémoire, 1 Gbit/s, 1 heure de fuzzing
- [ ] Publier une version numérotée. GitHub Actions est bloqué par la facturation : compiler et tester sur le PC en attendant

## 4. Lot 1 : indispensable avant StarLab

La taille est une estimation : **S** petite, **M** moyenne, **L** grande.

| N° | Fonctionnalité | Taille | Terminé quand |
|---|---|---|---|
| F1 | **Tout bloquer sauf une liste.** Les sites dangereux restent bloqués même s'ils sont dans la liste | M | Un site absent de la liste est refusé, en proxy et en DNS ; un site autorisé mais dangereux aussi |
| F2 ✅ | **Interdire les adresses internes** (10.x, 192.168.x, 127.x, IPv6 locale), vérifiées **après** la résolution du nom, et limiter aussi les ports en HTTP simple | M | `http://10.10.20.20` et un nom public qui pointe vers cette adresse sont refusés et notés |
| F3 | **Exceptions dans le PAC** : adresses à joindre sans Ferrox | S | Le poste ouvre le back-office en direct, et l'audit garde l'adresse du poste |
| F4 | **Protéger les secrets.** Fait : fichier pour Ferrox seul, secrets jamais renvoyés par la console. Reste : hacher le mot de passe | S | Aucun mot de passe en clair dans le fichier |
| F5 | **Console protégée** : HTTPS, jeton obligatoire hors de la machine, deux rôles (lecture, administration) | M | Impossible d'ouvrir la console à distance sans jeton ; un lecteur ne peut rien changer |
| F6 | **Journal des changements** : qui a modifié quoi, avec l'ancienne et la nouvelle valeur | S | Chaque changement de réglage laisse une ligne, sans secret |
| F7 | **Noter les refus d'accès** : client non autorisé, plafond atteint, connexion sans nom de site | S | Un poste inconnu qui essaie apparaît dans les journaux, sans les noyer |
| F8 | **Image Docker** : sans root, lecture seule, sonde de santé | M | `docker compose up` suffit, et les réglages survivent à un redémarrage |

**Ordre conseillé :** F1, F3, F5, F6, F7, la fin de F4, et F8 pour finir.

## 5. Lot 2 : surveiller au quotidien

| N° | Fonctionnalité | Taille | Terminé quand |
|---|---|---|---|
| F9 | **Un compte par employé**, avec son nom dans les journaux. Liaison chiffrée entre le poste et Ferrox, car Basic seul passe en clair | L | Deux employés sur le même poste sont distingués |
| F10 | **Connexions ouvertes en direct** : poste, site, durée, octets chaque seconde, bouton « couper » | M | Un téléchargement en cours s'affiche avant sa fin |
| F11 | **Règles par groupe** : guichet, conseiller, administration, avec des horaires | L | Un même site peut être ouvert à un groupe et fermé à un autre |
| F12 | **Envoi fiable des journaux** : TCP chiffré et file sur disque, à la place du syslog UDP qui peut perdre des lignes | M | Aucune ligne perdue après 10 minutes de coupure du serveur central |
| F13 | **Alertes envoyées** : e-mail (Mailpit dans le lab) ou webhook, regroupées | S | Une alerte haute arrive en moins d'une minute, sans répétition |
| F14 | **Suivi d'une alerte** : nouvelle, vue, expliquée, avec un commentaire | M | On sait qui a traité quoi |
| F15 | **Bloquer les contournements** : liste des DNS chiffrés publics, VPN et proxys web | S | Un navigateur réglé sur un DNS chiffré connu est bloqué et signalé |
| F16 | **Mode essai** : une règle note ce qu'elle aurait bloqué, sans bloquer | S | On peut préparer la liste de F1 sans gêner les employés |

**Conseil :** faire F16 en même temps que F1. Une semaine en mode essai donne la liste des sites vraiment utiles.

**Vie privée :** prévenir les employés que leur navigation est notée, garder les journaux 30 jours au plus, activer `mask_query`, et limiter l'accès à la console. Vérifier aussi les règles béninoises sur les données personnelles.

## 6. Lot 3 : volume, vitesse, carte et programmes

| N° | Fonctionnalité | Dépend de | Taille |
|---|---|---|---|
| F17 | **Volume** envoyé et reçu, par poste, par site, par heure et par jour. L'historique actuel ne garde que le total général | F10 | M |
| F18 | **Vitesse** en direct par poste, montante et descendante | F10 | S |
| F19 | **Carte des connexions** : quel poste parle à quel site, trait plus épais si le volume est grand | F17 | M |
| F20 | **Volume inhabituel** : alerte quand un poste dépasse nettement ses habitudes | F17 | M |
| F21 | **Quel programme se connecte** : lien avec Sysmon (Windows) ou eBPF (Linux) | F12 | L |
| F22 | **État de détection gardé** après un redémarrage | | M |

Ferrox seul ne voit jamais le programme : il faut un outil sur le poste. À décider quand le système des postes sera choisi.

## 7. Lot 4 : le grand public

**L'idée :** « voir et contrôler ce qui sort de chez soi, sans être expert ».

| Public | Installation | Besoin principal |
|---|---|---|
| Une personne | Sur son ordinateur | Bloquer pubs et sites dangereux, voir qui parle à quoi |
| Une famille | Petit boîtier (type Raspberry Pi) qui sert de DNS | Protéger tous les appareils, contrôle parental |
| Une petite structure ou une école | Mini-serveur | La même chose que StarLab, en plus simple |

**Ce qui le distingue :** Pi-hole et AdGuard Home filtrent le DNS. Ferrox ajoute le proxy web, le volume et la détection des comportements suspects, dans un seul programme.

### Un moteur, trois profils

| Réglage | Personnel | Famille | Entreprise (StarLab) |
|---|---|---|---|
| Politique | Bloque les dangers | Dangers et catégories par enfant | Tout bloqué sauf une liste |
| Mode principal | Proxy sur l'ordinateur | DNS | Proxy et DNS |
| Lecture du HTTPS | Non | Non | Non |
| Journaux | 7 jours, sur place | 7 jours, résumé | 30 jours, envoyés au serveur central |
| Comptes | Aucun | Un administrateur | Un par employé, avec rôles |

### Fonctionnalités

| N° | Fonctionnalité | Taille | Terminé quand |
|---|---|---|---|
| G1 | **Choix du profil** au premier lancement, en trois questions | M | Une personne non technique est protégée en moins de 5 minutes |
| G2 | **Installateur signé** pour Windows, macOS et Linux, plus une version ARM64 pour les petits boîtiers | L | Aucune alerte de sécurité à l'installation |
| G3 | **Proxy et DNS du système réglés tout seuls**, et remis comme avant à l'arrêt ou à la désinstallation | L | Ferrox arrêté ou en panne : Internet marche toujours |
| G4 | **Mises à jour signées**, avec retour en arrière | L | Une mise à jour falsifiée est refusée |
| G5 | **Pause et déblocage** : 10 minutes de pause, « autoriser ce site » en un clic | S | On débloque un site sans ouvrir les réglages |
| G6 | **Alertes en mots simples** : ce qui se passe, si c'est grave, quoi faire | M | Chaque type d'alerte a son explication |
| G7 | **Contrôle parental** : appareils nommés, horaires, catégories, recherche protégée | L | Un horaire s'applique à un seul appareil |
| G8 | **DNS chiffré pour les téléphones** (DoT, DoH côté client) | M | Un Android l'utilise comme « DNS privé » |
| G9 | **Vie privée** : aucune donnée envoyée, bouton « tout effacer », durée réglable | S | C'est écrit clairement et vérifiable dans le code |
| G10 | **Français et anglais**, clavier et lecteurs d'écran | M | Toute la console est utilisable sans souris |
| G11 | **Compatibilité** : WebSocket en HTTP simple, Brotli et zstd | M | Les sites courants marchent avec tous les profils |

**À vérifier avant la sortie :** le droit de redistribuer chaque liste de blocage, un audit de sécurité par une autre personne, et une adresse pour signaler une faille.

**À savoir :** quand un site HTTPS est bloqué, le navigateur affiche sa propre erreur, pas la page « Accès bloqué » de Ferrox. D'où l'intérêt d'une notification (G5, G6).

**Attention au risque de G3 :** aujourd'hui, si Ferrox s'arrête, la navigation s'arrête aussi. C'est voulu en entreprise, pas chez un particulier.

## 8. Ce qu'on ne fera pas

- **Remplacer nginx** devant le site ou l'API
- **Lire le HTTPS par défaut**, quel que soit le profil
- **Un VPN ou un antivirus** : ce sont d'autres métiers
- **Déchiffrer QUIC** : on le bloque au pare-feu, le navigateur revient tout seul au HTTPS classique

## 9. Ordre conseillé

| Étape | Contenu | Condition pour passer à la suite |
|---|---|---|
| 1 | Lot 0 | Une version numérotée, testée |
| 2 | Lot 1 et F16 | Les 8 critères sont vérifiés par des tests |
| 3 | Installation dans StarLab, une semaine en mode essai | E4 (postes) faite, règles de `fw-banque` posées par Jules |
| 4 | Blocage réel, puis lot 2 | Aucun site utile bloqué pendant une semaine |
| 5 | Lot 3 | Système des postes choisi |
| 6 | Lot 4, en commençant par G1, G3 et G5 | StarLab tourne depuis un mois sans incident |

StarLab sert ainsi de banc d'essai : ce qui tient dans une banque de lab pourra être simplifié pour le public.

## 10. À décider

| Question | Conseil | Qui |
|---|---|---|
| Où placer Ferrox ? | Une petite zone à part | felix, Jules |
| Tout bloquer sauf une liste, ou bloquer seulement les dangers ? | Tout bloquer sauf une liste, après une semaine d'essai | felix |
| Que se passe-t-il si Ferrox tombe ? | Les postes n'ont plus Internet, mais gardent le back-office | felix |
| Postes sous Windows ou Linux ? | À fixer avant F9 et F21 | felix, Jules |
| Où envoyer les journaux ? | Un serveur central, à choisir avec les alertes (E6) | felix, Jules |
| Ferrox grand public : gratuit ou payant ? | Le code est déjà sous licence MIT, donc libre. Un service autour (support, boîtier) pourrait être payant | felix |
