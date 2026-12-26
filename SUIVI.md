# Suivi du projet StarBank

Ce fichier dit où en est le projet, ce qui reste à faire et quelle solution est conseillée.
Dernière mise à jour : 26 décembre 2026.

**En bref :** tout le code prévu est écrit et poussé, API, back-office, portail et site. Tous les tests passent sur le PC, y compris sur un vrai PostgreSQL et un vrai Redis. Il reste surtout à installer et à sauvegarder.

**GitHub ne lance aucun test :** le compte est bloqué pour un problème de facturation, sur les deux dépôts. Tant que c'est le cas, lancer tous les tests sur le PC avant chaque livraison.

## Où on s'est arrêtés (26 décembre 2026)

Jules n'est pas disponible : felix prévoit de faire l'installation lui-même.

| Ordre | Suite | État |
|---|---|---|
| 1 | Vérifier que felix a les droits `sudo` nécessaires sur le serveur (blocs marqués « Jules » dans les guides) | À faire |
| 2 | Préparer les fichiers de réglages : `api-bancaire.env`, `mailpit.env`, `redis.env` | À faire |
| 3 | Sauvegarder la base et copier les clés hors du serveur (E1, `POUR-JULES.md` bloc 1) | À faire |
| 4 | Mettre à jour l'API **et** le back-office ensemble (`POUR-JULES.md`) | À faire |
| 5 | Faire le parcours bancaire complet (E2) | À faire |
| 6 | Passer le site en HTTPS (P1, E3) | À faire, **bloque la fin de l'étape 7** |
| 7 | Installer l'espace client (`PORTAIL.md`) | Blocs 1 à 5 possibles avant le HTTPS, pas le bloc 6 |

**Version à installer :** le dernier commit de `main` (`git rev-parse HEAD`), le même pour l'API, le back-office et le portail.

**Avant d'ouvrir le portail au public :** sauvegarde automatique (E1), HTTPS, et adresse réelle des visiteurs visible par le site (`PORTAIL.md`, bloc 6).

**Décidé :** portail en .NET, un seul programme en trois parties, JSON entre le portail et le navigateur. L'API reste en XML.

## Comment s'en servir

- Chaque tâche a un numéro (C1, E1…). Il suffit de dire « on fait C1 ».
- Statuts : **À faire**, **En cours**, **À décider**, **Fait**.
- Quand une tâche est finie, on change son statut dans le tableau et on ajoute une ligne à l'historique, en bas.

## Tableau de bord

| N° | Tâche | Priorité | Statut | Qui |
|---|---|---|---|---|
| E1 | Sauvegarder la base et les secrets | 1 | À faire | Jules, felix |
| E2 | Tester un parcours bancaire complet | 1 | À faire | felix |
| C1 | Clôturer une caisse oubliée la veille | 1 | Fait | Développement |
| C2 | Afficher le motif dans le journal d'audit | 1 | Fait | Développement |
| C3 | Lancer les tests automatiquement sur GitHub | 1 | Bloqué (facturation GitHub) | felix |
| C4 | Envoyer de vrais e-mails | 2 | En cours (code écrit, Mailpit à installer) | Développement, Jules |
| C5 | Enregistrer l'action et son audit ensemble | 2 | Fait | Développement |
| C6 | Garantir qu'il reste toujours un administrateur | 2 | Fait, à mettre en ligne | Développement |
| C7 | Fil d'Ariane du tableau de bord | 3 | Fait | Développement |
| C8 | Contrôle interne (soldes et caisses) | 3 | Fait, à mettre en ligne | Développement |
| C9 | Graphique des connexions des employés | 3 | Fait, à mettre en ligne | Développement |
| C10 | Lien à usage unique pour le mot de passe d'un employé | 2 | En cours (code écrit, à mettre en ligne) | Développement |
| C11 | Cache du back-office dans Redis | 2 | En cours (code écrit, conteneur à installer) | Développement, Jules |
| C12 | Refuser le changement de rôle d'un employé dont la caisse est ouverte | 2 | Fait, à mettre en ligne | Développement |
| C13 | Clôturer la caisse d'un guichetier absent | 2 | Fait, à mettre en ligne | Développement |
| C14 | Donner les clients d'un conseiller à un autre | 2 | Fait, à mettre en ligne | Développement |
| C15 | Faire un virement entre deux comptes | 2 | Fait, à mettre en ligne | Développement |
| C16 | Espèces attendues quand une opération est réglée un autre jour | 1 | Fait, à mettre en ligne | Développement |
| C17 | Suites de la relecture du 26/12 | 2 | En cours (2 règles à décider) | felix, Développement |
| E3 | Certificat reconnu par les navigateurs | 2 | À faire | Jules |
| E4 | Postes guichet et conseiller | 2 | À faire | Jules, felix |
| E5 | Administration réservée au bastion | 2 | À décider | Jules, felix |
| E6 | Alertes en cas de panne | 2 | À faire | Jules |
| P1 | Finir le site vitrine | 2 | En cours (HTTPS et coordonnées) | felix, Jules, Développement |
| P2 | Proxy Ferrox : filtrage, volume, vitesse et carte des connexions | 3 | À faire | Développement, Jules |
| P3 | Espace client et CoreSync | 3 | En cours (code écrit, à installer) | Développement |

## Déjà fait

- [x] API Core en production, avec sa base PostgreSQL et ses migrations
- [x] Back-office en production, accessible par Teleport
- [x] Double authentification avec QR code, testée sur le compte `admin`
- [x] Second compte administrateur créé
- [x] Mot de passe provisoire désactivé dans la configuration de l'API
- [x] Appels du back-office vérifiés contre la vraie API, en mémoire (118 tests)
- [ ] API relancée après ce changement (à confirmer par Jules)
- [ ] Un compte créé pour chaque rôle

---

## Corrections du code

### C1. Clôturer une caisse oubliée la veille

**Constat.** La clôture ne cherche que la caisse du jour (`GuichetService.CloturerAsync`). Une caisse oubliée reste donc ouverte pour toujours, sans comptage ni écart. Le guichetier peut quand même ouvrir sa caisse le lendemain.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Exiger la clôture de l'ancienne caisse avant d'en ouvrir une nouvelle (conseillé)** | Aucune caisse sans comptage | Une étape de plus le matin |
| B. Clôturer automatiquement à minuit | Rien à faire | Personne n'a compté les espèces, l'écart serait faux |
| C. Laisser un responsable clôturer, avec un motif | Règle le cas d'un guichetier absent | Un écran et un droit de plus |

**Choix conseillé :** A d'abord, puis C pour les absences.

**Terminé quand :**

- [x] l'ouverture est refusée tant qu'une ancienne caisse est ouverte ;
- [x] l'écran propose de clôturer cette caisse, avec sa date ;
- [x] l'écart est calculé sur les opérations du bon jour ;
- [x] la clôture tardive demande un motif, visible dans l'audit.

**Fait (option A).** L'option C est faite aussi : voir C13.

### C2. Afficher le motif dans le journal d'audit

**Constat.** L'API enregistre déjà le motif des actions sensibles, mais ne le renvoie pas dans le journal. Le back-office ne peut donc pas l'afficher.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Ajouter le motif à la réponse de l'API et au détail de la ligne (conseillé)** | Tableau lisible, aucune migration | Un clic pour lire le motif |
| B. Ajouter une colonne au tableau | Visible tout de suite | Tableau trop large, colonne souvent vide |

**Terminé quand :**

- [x] le motif apparaît dans le détail d'une action ;
- [x] une action sans motif n'affiche rien de vide ;
- [x] le test de contrat entre le back-office et l'API couvre ce champ.

**Fait (option A).** L'export signé ne contient pas le motif : son empreinte ne le couvre pas, et les anciens exports restent vérifiables.

### C3. Lancer les tests automatiquement sur GitHub

**Constat.** Les tests ne tournent que sur le PC du développeur. Un oubli peut donc partir en production.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. GitHub Actions à chaque push : compilation, puis tests en parallèle (conseillé)** | Aucun serveur à gérer | Dépend de GitHub |
| B. Script lancé avant chaque push sur le PC | Fonctionne sans GitHub | Facile à contourner, bloque le PC pendant les tests |

**Terminé quand :**

- [ ] les tests de l'API, du back-office et des contrats se lancent à chaque push ;
- [ ] un échec est visible sur le commit ;
- [ ] les bibliothèques vulnérables sont signalées.

**Écrit :** `.github/workflows/tests.yml`. Les cases se cochent après le premier passage réussi sur GitHub.

**Bloqué :** GitHub répond « account is locked due to a billing issue » et arrête chaque passage en quelques secondes. Une croix rouge sur un commit ne veut donc pas dire qu'un test échoue. Régler la facturation du compte, puis relancer.

**En attendant :** le 26/12/2026, tout a été lancé sur le PC : API 493, back-office 904, contrats 119, portail 22, y compris PostgreSQL 16 et Redis 8.2. Aucune faille connue dans les bibliothèques.

On n'envoie à Jules que des commits dont les tests sont verts.

### C4. Envoyer de vrais e-mails

**Constat de départ.** L'envoi était simulé. Un client ne reçoit donc ni son code d'activation, ni l'alerte de changement d'adresse. Le code n'est pas non plus écrit dans le journal : l'accès en ligne ne peut pas être activé pour de vrai.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Boîte de test interne, comme Mailpit (conseillé pour le lab)** | Gratuit, rien ne sort du lab | Ne joint pas de vraies adresses |
| **B. Service d'envoi par SMTP (conseillé ensuite)** | Bonne réception des messages | Compte à créer, sortie à ouvrir dans le pare-feu |
| C. Serveur de messagerie maison | Contrôle total | Souvent classé en indésirable, lourd à entretenir |

**Choix conseillé :** écrire un seul envoi SMTP, réglé sur A pour le lab et sur B ensuite.

**Terminé quand :**

- [x] les réglages SMTP sont dans `api-bancaire.env`, jamais dans Git ;
- [x] une panne d'e-mail ne bloque pas une opération bancaire ;
- [x] le code d'activation n'apparaît dans aucun journal ;
- [ ] un e-mail de l'API est arrivé dans Mailpit sur le serveur.

**Décision du 25/12/2026 :** option A (Mailpit) pour le lab, avec une file d'attente en base.

**Écrit :** l'e-mail est noté dans la table `Courriels` avec l'opération, puis envoyé dans les secondes qui suivent. En cas de panne, 8 essais sur environ 22 heures. Le code est tiré au moment de l'envoi : il n'est jamais en base. L'adresse est effacée une fois l'e-mail parti ou abandonné. Un code ne part plus si l'accès a été gelé, si le client est inactif ou si son adresse a changé entre-temps.

**À faire sur le serveur :** ajouter les lignes `Courriel__…` à `api-bancaire.env` **avant** la mise à jour (sans elles, l'API refuse de démarrer), créer `mailpit.env`, lancer `mailpit`, appliquer la migration `Courriels`. Voir `deploy/starlab/README.md`, partie 7.

**Reste possible :** un e-mail abandonné se voit seulement dans le journal de l'API.

### C5. Enregistrer l'action et son audit ensemble

**Constat.** La ligne d'audit est écrite juste après l'action, dans un enregistrement séparé (`AuditMiddleware`). Si cette écriture échoue, l'action existe sans trace dans le journal d'audit. Seul le journal technique signale l'échec.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Même transaction pour les actions qui modifient des données (conseillé)** | L'action et sa trace réussissent ou échouent ensemble | Modification délicate, à bien tester |
| B. File d'attente en base, recopiée ensuite dans l'audit | Aucune trace perdue | Un mécanisme de plus à surveiller |
| C. Garder l'existant et alerter en cas d'échec | Très simple | La trace peut encore manquer |

**Choix conseillé :** A pour les opérations d'argent, les comptes et les employés. Les lectures et les refus restent écrits comme aujourd'hui.

**Terminé quand :**

- [x] un échec d'audit annule l'action ;
- [x] aucune action n'est notée deux fois.

**Fait le 25/12/2026.** Toutes les routes qui modifient des données portent `[AuditTransactionnel]` : l'action et sa ligne d'audit sont validées ensemble. Un test refuse toute nouvelle route d'écriture qui l'oublie.

**Exception voulue :** la connexion, le changement de son propre mot de passe et la déconnexion gardent l'ancien fonctionnement. Un mot de passe faux doit être compté même si la demande est refusée ; une annulation effacerait ce compteur.

**Réglé avec C4 :** l'e-mail part maintenant après la validation, et son échec n'annule plus rien.

### C6. Garantir qu'il reste toujours un administrateur

**Constat.** L'API refuse de désactiver le dernier administrateur. Mais si deux administrateurs se désactivent au même instant, chaque demande peut encore voir l'autre actif, et les deux peuvent passer.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Transaction « sérialisable » : une des deux demandes est refusée (conseillé)** | Changement limité, sans migration | Se vérifie vraiment sur PostgreSQL seulement |
| B. Verrou PostgreSQL sur la gestion des administrateurs | Simple à comprendre | Propre à PostgreSQL |
| C. Règle dans la base (déclencheur) | Protège aussi hors de l'API | Règle métier cachée dans la base |

**Terminé quand :**

- [x] sur deux demandes simultanées, une seule réussit ;
- [x] la même protection couvre le changement de rôle.

**Codé le 25/12/2026.** La désactivation et le changement de rôle utilisent une transaction sérialisable. La demande devancée reçoit une réponse 409 : « La ressource a été modifiée par une autre opération. Réessayez. »

**Preuve sur PostgreSQL :** écrite dans `TransactionsPostgresTests` et lancée par GitHub à chaque envoi (tâche « Transactions sur PostgreSQL »), sur une base temporaire. Elle couvre aussi l'annulation réelle de C5. Passée le 26/12/2026 sur PostgreSQL 16, sur le PC. Sans la variable `STARBANK_TEST_POSTGRES`, ces tests sont ignorés.

### C7. Fil d'Ariane du tableau de bord

**Constat.** Sur la vue d'ensemble, un administrateur lit « StarBank > Administration > Tableau de bord », alors que le menu ouvert est « Conseiller ». Ce n'est pas un bug : le code affiche volontairement le métier de l'employé, et un test le vérifie.

| Option | Résultat |
|---|---|
| **A. Afficher l'espace ouvert, donc « Conseiller » (conseillé)** | Le fil d'Ariane et le menu disent la même chose |
| B. Garder le métier de l'employé | Rien à changer |

**Fait (option A).**

### C8. Contrôle interne

**Constat.** StarBank ne fait que des dépôts, des retraits et des virements entre ses propres comptes. Aucun relevé extérieur ne peut donc être comparé à nos opérations. Le contrôle utile aujourd'hui est interne.

**Fait, à mettre en ligne :**

- [x] chaque solde est comparé à la somme des opérations exécutées ou validées du compte, à chaque ouverture de l'écran ;
- [x] contrôle automatique une fois par jour, à partir de 6 h, gardé dans la table `ControlesSoldes` ; un solde faux est aussi écrit en erreur dans le journal de l'API ;
- [x] liste des écarts de caisse, à expliquer par un comptable (motif et trace dans l'audit), jamais par le guichetier de la caisse ;
- [x] liste des caisses des jours précédents jamais clôturées ;
- [x] écran « Contrôle interne » de la comptabilité, avec pastille dans le menu.

**Avant la mise en ligne :** passer la migration `ControleInterne`. Un compte dont le solde a été écrit directement en base, sans opération, apparaîtra comme faux dès le premier contrôle.

**Limite.** Une personne qui modifie dans la base à la fois une opération et le solde du compte n'est pas détectée.

**Plus tard : rapprochements avec d'autres banques.** À faire seulement si StarBank propose des virements vers l'extérieur : tables des relevés, import d'un fichier CSV, appariement par référence et montant, justification des écarts. L'écran « Rapprochements » reste une démonstration, masquée en production.

### C9. Graphique des connexions des employés

**But.** Voir d'un coup d'œil, dans l'espace Administration, qui se connecte et qui n'y arrive pas. Le journal d'audit note déjà chaque connexion : aucune nouvelle collecte, aucune migration.

**Fait, à mettre en ligne :**

- [x] écran « Connexions » : réussies et refusées par jour, sur 7 jours ;
- [x] les dix comptes les plus refusés, avec un lien vers leurs lignes du journal d'audit ;
- [x] réussie = mot de passe et code acceptés ; refusée = mot de passe ou code refusé, compte verrouillé ou limite d'essais atteinte.

**Limite.** Les essais arrêtés par le back-office lui-même (10 par minute) n'arrivent pas jusqu'à l'API : ils ne sont pas comptés.

Le volume, la vitesse et la carte des connexions réseau sont dans Ferrox (P2).

---

### C10. Lien à usage unique pour le mot de passe d'un employé

**Constat de départ.** Le mot de passe provisoire s'affichait à l'écran et se transmettait de vive voix. L'adresse e-mail des employés n'existait pas dans la base.

**Décision du 25/12/2026 :** envoyer par e-mail un lien à usage unique qui expire vite, jamais le mot de passe lui-même. Un e-mail peut être lu par d'autres.

**Dépend de :** C4 (vrai envoi d'e-mails) et d'une migration pour l'adresse e-mail des employés.

**Terminé quand :**

- [x] le lien ne marche qu'une fois et expire vite ;
- [x] seule l'empreinte du lien est gardée en base, et il n'apparaît dans aucun journal ;
- [x] le second facteur reste demandé à la connexion ;
- [x] un nouveau lien annule le précédent ;
- [ ] un lien reçu dans Mailpit ouvre la bonne page sur le serveur.

**Écrit :** la RH saisit l'adresse e-mail à la création ou sur la fiche, puis envoie le lien. L'employé ouvre la page « Choisir votre mot de passe » sur un poste de l'agence. L'ancien mot de passe marche jusque-là. Un changement d'adresse prévient l'ancienne et annule le lien en cours. Le mot de passe provisoire reste possible, pour une panne d'e-mail.

**À régler sur le serveur :** `BackOffice__Adresse` dans `api-bancaire.env`, avec l'adresse que les employés ouvrent vraiment (Teleport compris).

### C11. Cache du back-office dans Redis

**Décision du 25/12/2026 :** le cache du back-office passe de la mémoire du programme à Redis.

**Écrit :** connexions en cours, essais de mot de passe, images des employés et date du tableau de bord sont dans Redis, chiffrés (sauf les compteurs d'essais). Si Redis s'arrête, la mémoire du back-office prend le relais. L'API n'a pas de cache : un solde se lit toujours dans la base. La limite de 10 connexions par minute reste dans la mémoire du back-office.

**Terminé quand :**

- [x] une panne de Redis ne bloque pas la connexion ;
- [x] aucun jeton ni identifiant de cookie n'est lisible dans Redis ;
- [x] les tests passent sur un vrai Redis (sur le PC le 26/12/2026) ;
- [ ] `/health/redis` répond `Healthy` sur le serveur (guide : `deploy/starlab/REDIS.md`).

### C12 à C15. Caisses, portefeuilles et virements

- **C12 :** le changement de rôle est refusé tant que l'employé a une caisse ouverte. La désactivation reste possible.
- **C13 :** un comptable compte et clôture la caisse d'un absent, à partir du lendemain, jamais la sienne. Celui qui a compté ne peut pas expliquer l'écart.
- **C14 :** un administrateur donne tous les clients d'un conseiller à un autre, d'un coup. On ne peut pas les répartir entre plusieurs conseillers.
- **C15 :** un conseiller fait un virement avec le numéro du compte et le nom du titulaire. Un comptable le valide. Un virement en attente n'est pas déduit du solde affiché : le solde est revérifié à la validation.

### C16. Espèces attendues quand une opération est réglée un autre jour

**Constat.** Un gros retrait saisi un jour et validé le lendemain créait un faux manque dans la caisse.

**Règle de felix (26/12/2026) :** l'argent est remis le lendemain, par le même guichetier.

**Fait :** un retrait validé ou un dépôt rejeté après la clôture, ou un autre jour, sort de la caisse suivante du même guichetier. L'écran de la caisse montre ces règlements et leurs références. Sans migration. Les caisses déjà clôturées gardent leur écart.

**Limite.** Si le client revient plus tard, la caisse montre un excédent ce jour-là, puis un manque le jour du paiement.

### C17. Suites de la relecture du 26/12/2026

**Corrigé :** la RH ne peut plus prendre la main sur un compte Comptable, un texte illisible en XML ne bloque plus l'audit ni les demandes, une pièce déjà connue est refusée, seul le XOF est accepté, les demandes en ligne sont limitées à 10 par heure et par adresse, `/health` du portail lit sa base.

**À décider :**

| Question | Conseil |
|---|---|
| Après un changement de pièce d'identité, faut-il faire valider tous les retraits pendant 24 h ? | Oui : un conseiller et un complice pourraient sinon vider un compte jusqu'au seuil |
| Un client désactivé peut encore déposer, retirer et virer. Est-ce voulu ? | Non : refuser les retraits et les virements, garder les dépôts |

**Reste à corriger, sans urgence :**

- [ ] écrire un test pour chacune des corrections ci-dessus (seule la caisse en a) ;
- [ ] doublon de téléphone manqué quand l'indicatif +229 est absent ;
- [ ] refuser plusieurs demandes d'ouverture d'un coup, sans e-mail, et plafonner celles en attente ;
- [ ] message de compte verrouillé, qui révèle qu'un identifiant existe ;
- [ ] ouverture de compte renvoyée avec la même clé mais un autre dépôt : l'ancien compte est rendu sans erreur ;
- [ ] virement déjà enregistré puis renvoyé : il peut être refusé si le client a changé de conseiller entre-temps ;
- [ ] CoreSync : l'échec d'une étape ralentit toutes les autres à une minute ;
- [ ] second facteur du portail : l'avant-dernier code reste accepté pendant sa courte durée ;
- [ ] relire le back-office en entier : seuls les droits des pages et l'écran des demandes l'ont été.

## Serveur et exploitation

### E1. Sauvegarder la base et les secrets

**Constat.** Aucune sauvegarde n'existe. Si le serveur est perdu, les données et les clés le sont aussi.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Copie complète chaque nuit, chiffrée, envoyée hors du VPS (conseillé)** | Simple à faire et à restaurer | Jusqu'à une journée perdue |
| B. Archivage continu de PostgreSQL | Quelques minutes perdues au plus | Plus difficile à gérer |
| C. Image complète du VPS par l'hébergeur | Récupère tout le serveur | Au même endroit, restauration globale |

**Choix conseillé :** A maintenant, B si le projet reçoit de vraies données.

- [ ] Vérifier que les données de `db-core` sont dans un volume nommé, pas anonyme
- [ ] Donner un mot de passe au rôle `starbank_sauvegarde`
- [ ] Copier `api-bancaire.env` et `ca/ca.key` dans un coffre chiffré, hors du VPS
- [ ] Réussir une restauration de test

### E2. Tester un parcours bancaire complet

Avec des personnes ou des comptes différents, et des données inventées :

- [ ] RH : créer un guichetier et un conseiller
- [ ] Administrateur : créer un comptable
- [ ] Conseiller : créer un client, puis ouvrir un compte
- [ ] Guichetier : ouvrir sa caisse, puis faire un petit dépôt
- [ ] Guichetier : faire un dépôt au-dessus du seuil de validation
- [ ] Comptable : valider ce dépôt, puis en rejeter un autre
- [ ] Guichetier : faire un retrait, puis clôturer sa caisse
- [ ] Administrateur : retrouver chaque action dans le journal d'audit
- [ ] Vérifier qu'un guichetier ne peut pas ouvrir les écrans d'administration

### E3. Certificat reconnu par les navigateurs

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Nom de domaine et certificat Let's Encrypt (conseillé)** | Aucune alerte, renouvellement automatique | Un domaine à acheter |
| B. Autorité interne installée sur chaque poste | Gratuit | À refaire sur chaque appareil |

A évite aussi de dépendre d'un service extérieur pour le nom actuel de l'application.

### E4. Postes guichet et conseiller

**Constat.** Par Teleport, tous les employés arrivent avec la même adresse. Le journal distingue les employés, mais pas leurs postes. La limite d'essais de connexion par adresse est aussi partagée.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Ouvrir le back-office depuis un poste interne (conseillé)** | Chaque poste est reconnu | Des postes à installer et à entretenir |
| B. Continuer avec Teleport seul | Rien à installer | Tous les postes sont confondus |

### E5. Administration réservée au bastion

**Constat.** Le schéma d'origine prévoit l'administration depuis le bastion seulement. Aujourd'hui, un administrateur peut se connecter comme les autres employés.

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Teleport avec un accès réservé aux administrateurs (conseillé)** | Utilise l'outil en place | À régler avec Jules |
| B. Contrôle de l'adresse dans le back-office et nginx | Règle visible dans le projet | Demande d'abord des adresses distinctes (E4) |

### E6. Alertes en cas de panne

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Outil léger, comme Uptime Kuma, qui interroge les sondes (conseillé)** | Rapide à installer | Dit qu'un service est tombé, pas pourquoi |
| B. Prometheus, Grafana et Loki | Vue complète, avec les journaux | Plus lourd pour le VPS |

- [ ] Surveiller l'API, le back-office, la base, l'espace disque et l'âge de la dernière sauvegarde
- [ ] Écrire une page d'urgence : qui appeler, quoi couper, comment restaurer

---

## Autres projets

### P1. Finir le site vitrine (`starbank-web`)

**État au 26/12/2026.** Le site est un export statique. Chaque `git push` crée une Release, que le serveur installe tout seul dans les minutes qui suivent (`starbank-sync`). Le blocage de GitHub ne l'arrête pas : la Release part du PC. Dernière version publiée : `a209ff5`. Types, lint et construction passent, aucune faille connue dans les bibliothèques.

**Fait :**

- [x] parcours « Ouvrir un compte » et « Espace client » branchés sur le portail
- [x] services non ouverts marqués « Bientôt disponible », « d'ici 24 heures » retiré
- [x] 12 points de la relecture corrigés : numéro de client, session perdue, opérations du mauvais compte, demande corrigée puis renvoyée, configuration nginx du portail

**Reste à faire :**

- [ ] **activer HTTPS** : `deploy/nginx/starbank.conf` n'écoute que sur le port 80, le bloc 443 et la redirection restent à écrire. Sans HTTPS, personne ne peut se connecter à l'espace client
- [ ] activer les en-têtes de sécurité déjà écrits (`starbank-headers.conf`), puis HSTS une fois en HTTPS
- [ ] **remplacer l'adresse e-mail et le téléphone personnels** affichés sur le site (`src/content/site.ts`) par des coordonnées réservées au projet
- [x] date de secours du compte à rebours corrigée (15/01/2027), dans `src/lib/env.ts` et `.env.example`
- [ ] vérifier que le portail sera prêt pour cette date, ou la repousser
- [ ] brancher les formulaires de contact et de candidature : ils n'envoient rien et le disent au visiteur
- [ ] écrire des tests : le site n'en a aucun
- [ ] remplacer les photos provisoires

### P2. Proxy Ferrox pour les postes

**But.** Surveiller et filtrer les sorties Internet des postes. Ferrox ne se place pas entre le back-office et l'API.

**Détail :** place dans StarLab, état du code, fonctionnalités à développer et version grand public sont dans [FERROX.md](FERROX.md).

| Option | Avantage | Inconvénient |
|---|---|---|
| **A. Proxy déclaré dans le navigateur, sorties directes bloquées par le pare-feu (conseillé)** | Simple, sans lire le contenu | Un réglage par poste |
| B. Proxy transparent, par redirection | Rien à régler sur les postes | Règles réseau plus délicates |
| C. Interception HTTPS | Voit les pages et les fichiers | Peut lire les mots de passe : déconseillé |

**À ajouter à Ferrox avant l'installation :**

- [ ] mode « tout bloquer sauf une liste » ;
- [ ] refus des adresses internes comme destination ;
- [x] purge des journaux et masquage des paramètres d'adresse (déjà dans le code).

**Ensuite :**

- [ ] un compte par employé, sur une liaison chiffrée ;
- [ ] envoi fiable des alertes vers un serveur central ;
- [ ] image Docker ;
- [ ] audit du code.

#### Volume, vitesse et carte des connexions

**Constat.** Ferrox compte déjà les octets envoyés et reçus. Mais pour une connexion HTTPS, il ne donne le volume qu'à la fermeture. Il faut donc aussi le mesurer pendant la connexion pour afficher une vraie vitesse.

- [ ] Relever les octets de chaque connexion ouverte, une fois par seconde
- [ ] Graphique du **volume** : envoyé et reçu, par heure et par jour
- [ ] Graphique de la **vitesse** en direct : débit montant et descendant
- [ ] Classement des postes et des sites qui consomment le plus
- [ ] **Carte des connexions** : quel poste contacte quel site, avec un trait plus épais quand le volume est grand
- [ ] Alerte quand un poste dépasse son volume habituel
- [ ] Garder l'historique après un redémarrage

#### Savoir quel programme se connecte

Un proxy voit le poste et le site, mais pas le programme qui a ouvert la connexion. Il faut donc une source sur le poste lui-même.

| Option | Ce qu'elle apporte | Limite |
|---|---|---|
| **A. Sysmon sur les postes Windows (conseillé pour Windows)** | Programmes lancés et leurs connexions | Suivi des connexions à activer, beaucoup de lignes |
| **B. eBPF sur les postes Linux (conseillé pour Linux)** | Même information, depuis le noyau | Droits élevés, développement plus délicat |
| C. Protocoles de Rex (OSC 7501 et OSC 7577) | Un programme annonce son propre état dans le terminal | Ne surveille ni les autres programmes ni le réseau |

**Transport des données :**

- **WEF et WEC**, intégrés à Windows, envoient les événements des postes vers un serveur central.
- **Prometheus** peut relever les compteurs de volume et de vitesse de Ferrox.

**Place des protocoles de Rex.** OSC 7501 (Program Status Protocol) permet à un programme d'annoncer qu'il travaille, attend, a fini ou a échoué. OSC 7577 (Program Resume Protocol) indique au terminal comment relancer un programme. Ferrox pourrait utiliser le premier pour afficher son état quand on le lance à la main. C'est un petit confort, sans effet quand il tourne en service.

- [ ] Choisir le système des postes, Windows ou Linux
- [ ] Relier chaque connexion vue par Ferrox au programme du poste
- [ ] En option : afficher l'état de Ferrox avec OSC 7501

Sources : [OSC 7501](https://www.superlogical.com/rex/docs/build/program-status.md), [OSC 7577](https://www.superlogical.com/rex/docs/build/program-resume.md), [Sysmon](https://learn.microsoft.com/en-us/sysinternals/downloads/sysmon).

### P3. Espace client et CoreSync

**Dépend de :** P1, E1 et C4. Le code est écrit ; il reste à l'installer sur le serveur.

| Option pour relier le portail | Avantage | Inconvénient |
|---|---|---|
| **A. CoreSync copie le nécessaire dans une base séparée (conseillé)** | L'API reste invisible depuis Internet | Données en léger décalage |
| B. Le portail appelle l'API directement | Données immédiates | Expose le cœur bancaire |

**Architecture retenue : option A.** Le BFF est dans `svc-portail`, dans la zone DIGITAL.

| Flux | De | Vers | Rôle |
|---|---|---|---|
| 1 | Internet | `server-web` 10.10.10.10:443 | Seule porte d'entrée (le port 80 redirige vers HTTPS) |
| 2 | `server-web` | `svc-portail` 10.10.60.10:8443 | Espace client |
| 5 | `api-bancaire` 10.10.20.20 | `db-portail` 10.10.40.20:5432 | CoreSync : copie poussée par l'API, en sens unique |
| 6 | `svc-portail` | `db-portail` | Lecture de la copie et identités web |

Aucun flux de `svc-portail` vers `api-bancaire`. `svc-portail` contient trois parties : Identity (connexion),
Query (lecture des comptes) et BFF (sessions et réponses au site).

**Écrit (`src/Portail/`) :**

- activation avec le code reçu par e-mail : 5 essais, un seul usage, date de fin ;
- mot de passe de 12 caractères au moins, puis double authentification obligatoire ;
- session fermée après 5 minutes sans activité, ou 1 heure au plus ;
- comptes et opérations en lecture seule, limités au client connecté ;
- demande d'ouverture de compte (pays, identité, coordonnées, trois accords), 18 ans au moins, Bénin seulement.

**Site :** si le portail répond, il montre la demande de compte et l'espace client. Sinon, il garde la page « Service non disponible ».

**CoreSync (dans l'API, toutes les 10 secondes) :**

- copie les clients qui ont un accès en ligne, leurs comptes et leurs opérations ; n'écrit que les différences ;
- envoie l'empreinte du code d'activation (48 heures, un seul usage), jamais le code ;
- relève les demandes d'ouverture, les fait contrôler par l'API, puis les efface du portail après une heure ;
- relève la dernière connexion et la double authentification des clients.

**Back-office :** écran « Demandes d'ouverture », commun à tous les conseillers. « Créer le client » remplit la fiche et envoie au client
son numéro et son code par e-mail. « Refuser » efface ses informations et le prévient.

**Serveur :** image, compose, nginx, certificat, rôles de `db-portail` et guide sont dans `deploy/starlab/` (voir `PORTAIL.md`).

**Essayé le 26/12/2026 :** CoreSync, les migrations et les droits de `db-portail` sur PostgreSQL 16 (`PortailPostgresTests`). Activation, connexion et consultation par le client y passent aussi, avec le rôle `portail_app` (`PortailTests` avec `STARBANK_TEST_POSTGRES`).

**Étapes :**

1. Connexion du client, avec sa propre double authentification
2. Comptes et opérations en lecture seule
3. Demandes de virement, contrôlées et exécutées par l'API

---

## Ordre conseillé

1. **Sécuriser l'existant :** E1, avant toute mise à jour.
2. **Mise à jour :** toutes les corrections C1 à C16, en une seule livraison, puis E2.
3. **Débloquer GitHub :** C3, pour ne plus dépendre du PC.
4. **Ouvrir l'espace client :** E3 et P1 (HTTPS), puis P3.
5. **Fiabiliser :** C17 et E6.
6. **Ouvrir l'agence :** E4, E5, puis P2.

## Avant chaque livraison

- [ ] Tous les tests passent
- [ ] Aucun secret dans le commit
- [ ] Base sauvegardée si une migration est prévue
- [ ] Numéro complet du commit envoyé à Jules
- [ ] Après la mise en ligne : journaux relus, réponse `Healthy`, connexion essayée

## Historique

| Date | Changement |
|---|---|
| 24/12/2026 | API et back-office en ligne, première connexion administrateur |
| 25/12/2026 | Création de ce fichier |
| 25/12/2026 | Ferrox : ajout du volume, de la vitesse, de la carte des connexions et du suivi des programmes |
| 25/12/2026 | Back-office : photo sur la page de connexion, boutons et angles unifiés (4 px), chiffres clés séparés par des filets |
| 25/12/2026 | Back-office : gris éclaircis d'un cran, survol doux des cartes, contraste des textes mesuré ; photo de connexion entière et champs agrandis |
| 25/12/2026 | Nouveau logo (Oxanium ExtraBold, étoile redessinée) à l'essai sur la page de connexion |
| 25/12/2026 | Nouveau logo partout ; polices Encode Sans et Roboto ; écrans plus aérés, survols simplifiés, textes longs sur deux lignes |
| 25/12/2026 | Page de connexion refaite : photo d'immeuble en gris, séparation orange en biais, slogan et atouts |
| 25/12/2026 | Images rondes à la place des initiales : 20 dessins, choix du dessin ou envoi de sa photo dans « Mes paramètres ». Nouvelle table `Avatars` dans l'API : migration à appliquer avant la mise en ligne |
| 25/12/2026 | Bas du menu : temps de session restant bien visible (anneau et grand chiffre) ; icônes notifications, verrouillage et aide redessinées |
| 25/12/2026 | Corrections C1 (caisse oubliée), C2 (motif dans le journal d'audit) et C7 (fil d'Ariane) faites, sans migration ; C3 (tests sur GitHub) écrit, à confirmer au premier push |
| 25/12/2026 | Icônes redessinées : chrono dans l'anneau de fin de session, cloche au trait avec point rouge |
| 25/12/2026 | Page de connexion : cadre technique autour du formulaire, séparateur à décrochés à la place de la lame oblique |
| 25/12/2026 | Images par défaut selon le statut (employé devant son poste, administrateur en costume), dessins de nature pour les clients et au choix ; icône d'ordinateur portable pour les postes, « #1 » à la place de « ::1 » |
| 25/12/2026 | Page de connexion : séparateur et cadre sans bordure de 1 px, traits plus appuyés, triangles remplacés par le voile sombre |
| 25/12/2026 | Bas du menu : poste en gras sous « dans », à la taille de l'icône ; cartes de rôle carrées |
| 25/12/2026 | Contrôle complet du back-office dans un navigateur (données de démonstration) : tous les écrans, 61 opérations et fenêtres. Corrigé : « Verrouiller le poste » absent sur fenêtre étroite, images des clients dans quatre tableaux, fenêtres (curseur sur le premier champ, boutons à droite, croix alignée), ouverture de compte, message de clôture |
| 25/12/2026 | Export du journal d'audit : l'auteur et la date de création sont maintenant dans l'empreinte (attribut `Version="2"`). Les anciens exports restent vérifiables, sans migration |
| 25/12/2026 | C5 : une action qui modifie des données et sa ligne d'audit sont enregistrées dans la même transaction. C6 : transaction sérialisable pour la désactivation et le changement de rôle, réponse 409 affichée comme un refus au back-office ; preuve sur PostgreSQL à faire |
| 25/12/2026 | Tests sur un vrai PostgreSQL ajoutés à GitHub : demandes simultanées, annulation d'une action sans trace, double envoi. Nouveau test : un modèle modifié sans migration est signalé |
| 25/12/2026 | Page de connexion : retour de la lame orange en biais ; le cadre du formulaire est gardé |
| 25/12/2026 | Fiche employé : bouton « Changer le rôle », avec motif obligatoire ; le rôle demandé est noté dans l'audit. Tâche C10 ajoutée (lien à usage unique) |
| 25/12/2026 | Back-office : cartes de choix toutes carrées, icônes « Désactivés » et « Mots de passe provisoires », transitions fluides, connexion sans filet entre les atouts ; contrôle de l'horloge du VPS ajouté au guide de déploiement |
| 25/12/2026 | Back-office : la pagination montre toujours la page d'avant et celle d'après ; nouvelles icônes (attente, historique, validé, rejeté, réussite, connexions, encours, cadenas, accès en ligne, calendrier, e-mail, employé) ; transitions à 0,5 s |
| 25/12/2026 | Page de connexion : un seul fond pour toute la partie droite, décor redessiné en un seul motif d'angle répété |
| 25/12/2026 | Page de connexion : icônes des trois atouts agrandies (64 px), en blanc et orange ; puce avec cadenas pour la sécurité |
| 25/12/2026 | Page de connexion : slogan en Michroma. Nettoyage du code : pagination et étapes partagées, code inutile retiré |
| 25/12/2026 | C4 : file d'attente des e-mails en base (nouvelle table `Courriels`), envoi SMTP avec essais répétés, Mailpit proposé pour le lab. Migration et réglages à passer avant la mise en ligne |
| 25/12/2026 | C11 : cache du back-office dans Redis, avec secours en mémoire ; guide d'installation pour Jules (`deploy/starlab/REDIS.md`) |
| 26/12/2026 | C10 : lien à usage unique (15 minutes) pour choisir son mot de passe, adresse e-mail des employés, page « Choisir votre mot de passe ». Migration `LienMotDePasse` et réglage `BackOffice__Adresse` à passer avant la mise en ligne |
| 26/12/2026 | C8 redéfini en contrôle interne : soldes recalculés, contrôle automatique quotidien, écarts de caisse expliqués, caisses oubliées. Migration `ControleInterne` à passer avant la mise en ligne |
| 26/12/2026 | C9 : écran « Connexions » de l'administration, 7 jours de connexions réussies et refusées, comptes les plus visés. Sans migration |
| 26/12/2026 | C12 à C15 : changement de rôle bloqué si une caisse est ouverte, clôture pour un absent, transfert de clients, virement entre deux comptes. Migration `ClotureParComptable` à passer avant la mise en ligne |
| 26/12/2026 | P3 : architecture du portail notée (`svc-portail`, `db-portail`, CoreSync), portail en .NET |
| 26/12/2026 | P3 : portail client `svc-portail` écrit avec des données de démonstration (activation, connexion, double authentification, comptes). Pas encore branché au site ni à `db-portail` |
| 26/12/2026 | P3 : site branché au portail : demande de compte, activation, connexion et consultation. Page « Service non disponible » gardée si le portail ne répond pas |
| 26/12/2026 | P3 : CoreSync, écran des demandes d'ouverture et préparation du serveur (`PORTAIL.md`). Le code d'activation expire après 48 heures |
| 26/12/2026 | Relecture avant installation : droits de la RH sur les comptes, textes illisibles en XML, pièce en double, XOF seul, limite des demandes en ligne, sonde du portail sur sa base. 1522 tests passent, plus les tests PostgreSQL et Redis lancés sur le PC. Restent à décider : changement de pièce puis retrait, client désactivé encore servi au guichet |
| 26/12/2026 | Caisse : une opération validée ou rejetée après la clôture (ou un autre jour) se règle dans la caisse suivante du même guichetier. L'écran de la caisse montre ces règlements |
| 26/12/2026 | Analyse des deux projets : ce fichier est remis à jour, C6 terminé, C16 et C17 ajoutés, P1 réécrit. GitHub reste bloqué par la facturation |
| 26/12/2026 | P2 : code de Ferrox relu, fonctionnalités à développer pour StarLab et pour le grand public notées dans `FERROX.md` |
