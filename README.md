<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="src/BackOffice/StarBank.BackOffice/wwwroot/img/logo-starbank.svg">
  <img src="docs/images/logo-starbank-fond-clair.svg" alt="StarBank" width="380">
</picture>

# StarBank - Core API, back-office et espace client

**API bancaire interne : clients, comptes, transactions, employés et audit.**
**Back-office des agences et espace client**

![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-5C2D91?style=for-the-badge&logo=dotnet&logoColor=white)
![EF Core](https://img.shields.io/badge/EF_Core-68217A?style=for-the-badge&logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL_16-4169E1?style=for-the-badge&logo=postgresql&logoColor=white)
![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white)
![XML](https://img.shields.io/badge/XML_only-E34F26?style=for-the-badge&logo=xml&logoColor=white)
![nginx](https://img.shields.io/badge/nginx-009639?style=for-the-badge&logo=nginx&logoColor=white)

![Razor Pages](https://img.shields.io/badge/Razor_Pages-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![htmx](https://img.shields.io/badge/htmx_2-3366CC?style=for-the-badge&logo=htmx&logoColor=white)
![Serilog](https://img.shields.io/badge/Serilog-1C3D5A?style=for-the-badge&logoColor=white)
![xUnit](https://img.shields.io/badge/xUnit-5E2750?style=for-the-badge&logoColor=white)

</div>

---

##  Place dans le réseau

```mermaid
flowchart TB
    E([Employé]) --> T[Teleport]
    T -->|HTTPS| B
    C([Client, Internet]) -->|HTTPS :443| W

    subgraph DMZ["DMZ · 10.10.10.0/24"]
        W["server-web 10.10.10.10<br/>site vitrine"]
    end
    subgraph DIGITAL["DIGITAL · 10.10.60.0/24"]
        P["svc-portail 10.10.60.10<br/>espace client"]
    end
    subgraph LAN["LAN · 10.10.30.0/24"]
        B["intranet-rh 10.10.30.10<br/>back-office et Redis"]
    end
    subgraph CORE["CORE · 10.10.20.0/24"]
        A["api-bancaire 10.10.20.20<br/>API et CoreSync"]
        M["mailpit<br/>e-mails du lab"]
    end
    subgraph DATA["DATA · 10.10.40.0/24"]
        D[("db-core 10.10.40.10")]
        DP[("db-portail 10.10.40.20")]
    end

    W -->|:8443| P
    P -->|:5432| DP
    B -->|:443| A
    A -->|:5432| D
    A -->|CoreSync :5432| DP
    A -->|SMTP| M
```

Entre deux zones, tout passe par le pare-feu `fw-banque`, qui bloque ce qui n'est pas prévu. Deux règles à retenir :

- **seul le back-office joint l'API** : ni le site, ni l'espace client, ni Internet ;
- **l'espace client lit une copie** : c'est l'API qui remplit `db-portail`, jamais le portail qui interroge l'API.

L'espace client, `db-portail`, CoreSync, Mailpit et Redis sont écrits mais pas encore installés sur le serveur, et le site y est encore en HTTP : l'état à jour est dans [SUIVI.md](SUIVI.md). Le site vitrine est dans un dépôt séparé, `starbank-web`.

##  Fonctionnalités

| | |
|---|---|
|  **Banque** | Clients, comptes courant/épargne, dépôts, retraits, virements |
|  **Validation** | Les transactions sont saisies puis validées : le saisisseur ne peut pas valider sa propre opération (principe des quatre yeux) |
|  **Sécurité** | Mot de passe puis code d'une application d'authentification, jeton JWT, droits par rôle, révocation immédiate, limite de tentatives de connexion, mot de passe choisi par un lien à usage unique (15 minutes) ou provisoire à changer |
|  **Audit** | Chaque appel est journalisé, et une action qui modifie des données est enregistrée dans la même transaction que sa trace ; export XML signé (HMAC-SHA256) et vérifiable |
|  **Admin** | Tableau de bord, recherche globale, détection de force brute, déconnexion forcée |

## Architecture

Trois programmes, déployés séparément :

| Dossier | Programme | Parle à |
|---|---|---|
| `src/ApiCore/` | API bancaire, en XML | `db-core`, et `db-portail` par CoreSync |
| `src/BackOffice/` | Écrans des employés ([détail](#back-office)) | l'API seulement |
| `src/Portail/` | Espace client, en JSON ([détail](#portail-client)) | `db-portail` seulement |

`src/StarBank.Contrats.Tests/` vérifie que les trois se comprennent. `deploy/starlab/` contient l'installation sur le serveur.

L'API elle-même :

```
src/ApiCore/
  StarBank.Domain          Entités, enums, règles métier (aucune dépendance)
  StarBank.Application     Services, DTO XML, abstractions, CoreSync
  StarBank.Infrastructure  EF Core + PostgreSQL, migrations, e-mails, hachage des mots de passe
  StarBank.Api             Contrôleurs, JWT, autorisations, audit, tâches de fond
  StarBank.Api.Tests       xUnit : règles, routes et droits, plus des tests sur PostgreSQL
```

##  Démarrage

**Prérequis :** .NET 10 SDK, PostgreSQL 16 (la version du serveur), `dotnet-ef`.

```bash
# 1. Secrets (jamais dans le dépôt)
cd src/ApiCore/StarBank.Api
dotnet user-secrets set "ConnectionStrings:StarBank" "Host=localhost;Database=starbank;Username=starbank_api;Password=..."
dotnet user-secrets set "Jwt:Cle" "<base64, 32 octets minimum>"
dotnet user-secrets set "SecondFacteur:Cle" "<base64, 32 octets>"
dotnet user-secrets set "Pieces:Cle" "<base64, 32 octets minimum>"
dotnet user-secrets set "Audit:CleEmpreinte" "<base64, 32 octets minimum>"
dotnet user-secrets set "Amorcage:Administrateur:Login" "admin"
dotnet user-secrets set "Amorcage:Administrateur:MotDePasse" "..."

# 2. Base de données (depuis la racine du dépôt)
cd ../../..
dotnet ef database update -p src/ApiCore/StarBank.Infrastructure -s src/ApiCore/StarBank.Api --context StarBankDbContext

# 3. Lancement → http://localhost:5025
dotnet run --project src/ApiCore/StarBank.Api
```

Le fichier [`StarBank.Api.http`](src/ApiCore/StarBank.Api/StarBank.Api.http) contient un exemple prêt à l'emploi pour chaque route.

##  Rôles

| Rôle | Droits |
|---|---|
| Guichetier | Consulter, tenir sa caisse, saisir dépôts et retraits d'espèces |
| Conseiller | Gérer les clients et comptes de son portefeuille, saisir des virements |
| Comptable | Consulter, valider ou rejeter les opérations |
| RH | Gérer les employés (hors administrateurs) |
| Administrateur | Tout, plus `/api/admin` et l'audit |

## Routes principales

| Préfixe | Contenu |
|---|---|
| `/api/auth` | Connexion en deux étapes, profil, changement de mot de passe |
| `/api/clients` · `/api/comptes` | Clientèle et comptes |
| `/api/conseillers` · `/api/demandes-acces` | Portefeuille du conseiller, accès en ligne des clients |
| `/api/guichet` | Caisse, dépôts et retraits d'espèces |
| `/api/controle` | Contrôle interne : soldes recalculés, écarts de caisse et caisses non clôturées |
| `/api/ouvertures` | Demandes d'ouverture de compte venues du site |
| `/api/transactions` | Virements, validation, rejet, décisions |
| `/api/employes` | Création, rôle, désactivation, réinitialisation |
| `/api/audit` · `/api/admin` | Journal, statistiques, sécurité, export |
| `/health` | Sonde de santé (sans authentification) |

## Production

- **Secrets :** passés en variables d'environnement, par exemple `ConnectionStrings__StarBank` et `Jwt__Cle`.
- **Clé des exports d'audit (`Audit__CleEmpreinte`) :** signe (HMAC-SHA256) chaque export du journal d'audit. Gardez-la hors de la base et de ses sauvegardes : qui écrit en base sans la détenir ne peut pas fabriquer un export reconnu authentique. La changer rend invérifiables les exports déjà produits ; les exports SHA-256 d'avant cette clé restent vérifiables, mais seul le journal en base fait foi pour eux.
- **Rôles PostgreSQL :** appliquez les migrations avec un rôle propriétaire des tables, et faites tourner l'API avec un autre rôle, qui n'en est pas propriétaire. Le journal d'audit est en ajout seul (déclencheurs refusant `UPDATE`, `DELETE` et `TRUNCATE` sur `JournauxAudit`) ; seul le propriétaire peut retirer ces déclencheurs. Droits du rôle de l'API : `SELECT, INSERT, UPDATE, DELETE` sur les autres tables, mais seulement `SELECT, INSERT` sur `JournauxAudit` :

  ```sql
  GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO starbank_api;
  REVOKE UPDATE, DELETE, TRUNCATE ON "JournauxAudit" FROM starbank_api;
  ```
- **E-mails (`Courriel__Serveur`, `Courriel__Port`, `Courriel__Chiffrement`, `Courriel__Expediteur`) :** obligatoires, sinon l'API refuse de démarrer. `Courriel__Utilisateur` et `Courriel__MotDePasse` demandent le chiffrement. Chaque e-mail est noté en base avec l'opération (table `Courriels`, sans aucun code), puis envoyé et réessayé en cas de panne. En développement, `Courriel:Simulation` vaut `true` : rien ne part.
- **Adresse du back-office (`BackOffice__Adresse`) :** obligatoire, en https, sinon l'API refuse de démarrer. C'est le début des liens envoyés aux employés pour choisir leur mot de passe : mettez l'adresse qu'ils ouvrent vraiment. Un lien sert une fois et expire 15 minutes après l'envoi ; la base n'en garde que l'empreinte.
- **Administrateur initial :** son mot de passe, lu dans la configuration, est provisoire : il doit le changer à sa première connexion. Une fois le compte créé, retirez la section `Amorcage`.
- **nginx :** placé sur le même hôte que l'API, pour qu'elle connaisse l'adresse IP réelle des clients.
- **Adresse du poste :** le back-office transmet l'adresse du poste dans `X-Forwarded-For`. Chaîne attendue : poste (10.10.30.x), back-office, nginx (qui ajoute l'adresse du back-office, `$proxy_add_x_forwarded_for`), API ; l'API lit deux sauts. Elle ne fait confiance à cet en-tête que s'il vient du loopback ou d'une adresse de `Reseau:ProxysDeConfiance` (liste d'adresses IP, par exemple `Reseau__ProxysDeConfiance__0`) ; `Reseau:ReseauxDeConfiance` accepte des réseaux CIDR. **Mettez-y l'adresse du serveur du back-office.** Sans elle, l'en-tête est ignoré : toute l'agence partage alors les 10 essais par minute de la connexion et le journal d'audit enregistre l'adresse du serveur au lieu de celle du poste. Une adresse illisible empêche le démarrage.

## Back-office

Application web interne des employés, en **ASP.NET Core Razor Pages** rendues côté serveur : pas de frontend séparé. htmx sert aux filtres et aux onglets sans rechargement ; le JavaScript natif se limite aux boîtes de confirmation et au confort de saisie. Le back-office n'accède jamais à la base : il appelle l'API Core en XML avec le jeton de l'employé connecté.

### Architecture

```
src/BackOffice/
  StarBank.BackOffice                 Hôte : connexion, mise en page, sécurité, journal Serilog
  StarBank.BackOffice.Commun          Composants partagés (Tag Helpers), clients de l'API Core, policies
  StarBank.BackOffice.Guichet         Module Guichet          (rôle Guichetier)
  StarBank.BackOffice.Conseil         Module Conseil          (rôle Conseiller)
  StarBank.BackOffice.Comptabilite    Module Comptabilité     (rôle Comptable)
  StarBank.BackOffice.RH              Module RH               (rôle RH)
  StarBank.BackOffice.Administration  Module Administration   (rôle Administrateur)
  StarBank.BackOffice.Tests           xUnit : policies, validation, une page par test d'intégration
```

Chaque module est une Razor Class Library qui implémente `IModuleBackOffice` : nom, rôle requis, entrées de menu. L'hôte découvre les modules au démarrage, et chaque employé ne voit que ceux de son rôle.

### Sécurité

- **Connexion en deux étapes :** identifiant et mot de passe, puis code de l'application d'authentification. La session ne s'ouvre qu'après le code.
- **Session :** cookie `__Host-` HttpOnly, Secure, SameSite Strict ; 8 h au plus.
- **Protections :** antiforgery sur tous les POST ; en-têtes CSP, HSTS, `X-Content-Type-Options` ; aucun script ni style inline.
- **Accès :** une policy par rôle ; connexion limitée au réseau interne et à 10 essais par minute et par poste.
- **Journal :** les téléphones et e-mails sont masqués dans le journal local.

### Production

- **Déploiement sur StarLab :** `src/BackOffice/Dockerfile` et [deploy/starlab/README.md](deploy/starlab/README.md), partie 6.
- **`BackOffice__DossierCles` :** dossier conservé pour les clés des cookies ; sans lui, chaque redémarrage déconnecte tous les employés.
- **`Redis__Adresse` et `Redis__MotDePasse` :** cache du back-office ([REDIS.md](deploy/starlab/REDIS.md)). Sans adresse, le cache reste en mémoire, comme en développement. Les valeurs sont chiffrées, et une panne de Redis ne bloque pas le back-office.
- **`SSL_CERT_FILE` :** certificat de l'autorité interne qui a signé celui de l'API.
- **Sondes :** `/health` (le back-office seul), `/health/api` (sa liaison avec l'API) et `/health/redis` (son cache). La cause d'une panne est dans le journal.

### Démarrage

**Prérequis :** .NET 10 SDK. L'API Core doit tourner (voir plus haut), sauf pour la connexion de démonstration.

```bash
cd src/BackOffice/StarBank.BackOffice

# L'adresse de l'API Core est déjà dans appsettings.Development.json (http://localhost:5025/)

# Lancement → https://localhost:7099
dotnet run
```

**Mode démonstration**, sans API ni base, pour parcourir tous les écrans avec des données factices :

```bash
dotnet run --project src/BackOffice/StarBank.BackOffice --launch-profile demo
```

Mot de passe `starbank-demo` et code `123456` pour tous les comptes : `admin` (tous les modules), `conseiller.02`, `guichet.01`, `compta.01`, `rh.01`, et `conseiller.09` (mot de passe provisoire à changer). Ces valeurs sont dans `Properties/launchSettings.json`, un fichier de développement qui n'est jamais publié : elles n'ouvrent rien sur un vrai serveur.

En développement, back-office et API tournent sur localhost : le loopback est de confiance, rien à configurer. En production, le back-office doit être déclaré dans `Reseau:ProxysDeConfiance` côté API (voir Production), et ses propres proxys dans `BackOffice:ProxysDeConfiance` pour qu'il voie l'adresse réelle du poste.

`ApiCore:Factices:<Nom>` remplace, écran par écran, l'API par des données de démonstration ; `appsettings.Development.json` les active toutes, sauf la connexion. L'écran Rapprochements n'existe qu'en démonstration : l'API n'a pas encore ces routes, et sans ce réglage il disparaît du menu. En production, `ApiCore:Factices` empêche le démarrage. Pour voir les autres états du tableau de bord : `--ApiCore:Demo:EtatTableauDeBord=vide` (ou `erreur`) au lancement.

## Portail client

`src/Portail/` est le serveur de l'espace client (`svc-portail`, 10.10.60.10). Le navigateur lui parle en JSON, sous `/bff`. Il lit `db-portail` et n'appelle jamais l'API.

**CoreSync**, dans l'API, relie les deux : toutes les 10 secondes, il copie dans `db-portail` les clients qui ont un accès en ligne, leurs comptes et leurs opérations, puis relève les demandes d'ouverture et les dates de connexion. Il lui faut `ConnectionStrings:Portail` et `Portail:CleCodes` ; sans ces deux réglages, l'API marche sans espace client. Mise en ligne : [`PORTAIL.md`](deploy/starlab/PORTAIL.md).

| Partie | Rôle |
|---|---|
| `Identite` | Activation, mot de passe, double authentification, sessions |
| `Consultation` | Comptes et opérations, limités au client connecté |
| `Bff` | Adresses appelées par le site, limites d'essais, messages d'erreur |

```bash
# Données inventées, en mémoire → http://localhost:5090
dotnet run --project src/Portail/StarBank.Portail --launch-profile demo
```

Pour l'essai : client `CLI-100001`, code d'activation `246810`. Ce mode est interdit en production.

## Tests

Sans base de données ni serveur :

```bash
dotnet test src/ApiCore/StarBank.Api.Tests
dotnet test src/BackOffice/StarBank.BackOffice.Tests
dotnet test src/Portail/StarBank.Portail.Tests
dotnet test src/StarBank.Contrats.Tests
```

`StarBank.Contrats.Tests` branche le vrai back-office sur la vraie API, en mémoire : routes, rôles, format XML, connexion et chaque écran. Il compare aussi les tables de `db-portail` vues par l'API et par le portail. Il échoue si l'un change sans l'autre.
