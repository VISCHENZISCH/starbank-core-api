<div align="center">

# StarBank - Core API

**API bancaire interne : clients, comptes, transactions, employés et audit.**
Réservée au réseau interne, elle échange uniquement en XML.

![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-5C2D91?style=for-the-badge&logo=dotnet&logoColor=white)
![EF Core](https://img.shields.io/badge/EF_Core-68217A?style=for-the-badge&logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL_17-4169E1?style=for-the-badge&logo=postgresql&logoColor=white)
![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white)
![XML](https://img.shields.io/badge/XML_only-E34F26?style=for-the-badge&logo=xml&logoColor=white)
![nginx](https://img.shields.io/badge/nginx-009639?style=for-the-badge&logo=nginx&logoColor=white)

</div>

---

##  Place dans le réseau

```mermaid
flowchart LR
    I([Internet]) -->|TCP :80| FW{{fw-banque<br/>FORWARD DROP}}
    FW -->|DNAT| W[DMZ · server-web<br/>10.10.10.10]
    W -->|:80| A[CORE · api-bancaire<br/>10.10.20.20]
    L[LAN · postes<br/>10.10.30.0/24] -->|:80| A
    A -->|:5432| D[(DATA · db-clients<br/>10.10.40.10)]
```

Le site vitrine se trouve dans un dépôt séparé. Ce dépôt contient l'API de la zone **CORE**.

##  Fonctionnalités

| | |
|---|---|
|  **Banque** | Clients, comptes courant/épargne, dépôts, retraits, virements |
|  **Validation** | Les transactions sont saisies puis validées : le saisisseur ne peut pas valider sa propre opération (principe des quatre yeux) |
|  **Sécurité** | Jeton JWT, droits par rôle, révocation immédiate, limite de tentatives de connexion, mot de passe provisoire à changer |
|  **Audit** | Chaque appel est journalisé ; export XML signé d'une empreinte SHA-256 vérifiable |
|  **Admin** | Tableau de bord, recherche globale, détection de force brute, déconnexion forcée |

## Architecture

```
StarBank.Domain          Entités, enums, règles métier (aucune dépendance)
StarBank.Application     Services, DTO XML, abstractions
StarBank.Infrastructure  EF Core + PostgreSQL, migrations, hachage des mots de passe
StarBank.Api             Contrôleurs, JWT, autorisations, middleware d'audit
```

##  Démarrage

**Prérequis :** .NET 10 SDK, PostgreSQL 17, `dotnet-ef`.

```bash
# 1. Secrets (jamais dans le dépôt)
cd StarBank.Api
dotnet user-secrets set "ConnectionStrings:StarBank" "Host=localhost;Database=starbank;Username=starbank_api;Password=..."
dotnet user-secrets set "Jwt:Cle" "<base64, 32 octets minimum>"
dotnet user-secrets set "Amorcage:Administrateur:Login" "admin"
dotnet user-secrets set "Amorcage:Administrateur:MotDePasse" "..."

# 2. Base de données
cd ..
dotnet ef database update -p StarBank.Infrastructure -s StarBank.Api

# 3. Lancement → http://localhost:5025
dotnet run --project StarBank.Api
```

Le fichier [`StarBank.Api.http`](StarBank.Api/StarBank.Api.http) contient un exemple prêt à l'emploi pour chaque route.

##  Rôles

| Rôle | Droits |
|---|---|
| Guichetier | Consulter, saisir des opérations |
| Conseiller | Consulter, gérer clients et comptes, saisir des opérations |
| Comptable | Consulter, valider ou rejeter les opérations |
| RH | Gérer les employés (hors administrateurs) |
| Administrateur | Tout, plus `/api/admin` et l'audit |

## Routes principales

| Préfixe | Contenu |
|---|---|
| `/api/auth` | Connexion, profil, changement de mot de passe |
| `/api/clients` · `/api/comptes` | Clientèle et comptes |
| `/api/transactions` | Saisie, validation, rejet |
| `/api/employes` | Création, rôle, désactivation, réinitialisation |
| `/api/audit` · `/api/admin` | Journal, statistiques, sécurité, export |
| `/health` | Sonde de santé (sans authentification) |

## Production

- **Secrets :** passés en variables d'environnement, par exemple `ConnectionStrings__StarBank` et `Jwt__Cle`.
- **Administrateur initial :** une fois créé, retirez la section `Amorcage`.
- **nginx :** placé sur le même hôte que l'API, pour qu'elle connaisse l'adresse IP réelle des clients.
