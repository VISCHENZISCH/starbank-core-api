# syntax=docker/dockerfile:1
#
# API Core StarBank (api-bancaire, StarLab 10.10.20.20). Contexte de construction : la racine du dépôt.
#
#   API (cible par défaut) :
#     docker build -f src/ApiCore/Dockerfile -t starbank-api .
#   Migrations, à lancer une fois avant chaque nouvelle version de l'API, avec le rôle PROPRIÉTAIRE des tables :
#     docker build -f src/ApiCore/Dockerfile --target migrations -t starbank-api-migrations .
#
# Depuis GitHub, sans cloner (docker compose) :
#   build:
#     context: https://github.com/VISCHENZISCH/starbank-core-api.git#main
#     dockerfile: src/ApiCore/Dockerfile
#
# Aucun secret dans l'image : clés, mot de passe de la base et compte d'amorçage arrivent par variables
# d'environnement au lancement (voir README, Production).

ARG DOTNET_VERSION=10.0
ARG EF_VERSION=10.0.16

# ---------- Construction ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src

# Restauration d'abord, à partir des seuls .csproj : la couche reste en cache tant que les dépendances ne changent pas.
COPY src/ApiCore/StarBank.Domain/StarBank.Domain.csproj                 src/ApiCore/StarBank.Domain/
COPY src/ApiCore/StarBank.Application/StarBank.Application.csproj       src/ApiCore/StarBank.Application/
COPY src/ApiCore/StarBank.Infrastructure/StarBank.Infrastructure.csproj src/ApiCore/StarBank.Infrastructure/
COPY src/ApiCore/StarBank.Api/StarBank.Api.csproj                       src/ApiCore/StarBank.Api/
RUN dotnet restore src/ApiCore/StarBank.Api/StarBank.Api.csproj

# Le code des quatre projets de l'API seulement (ni tests ni back-office).
COPY src/ApiCore/StarBank.Domain/         src/ApiCore/StarBank.Domain/
COPY src/ApiCore/StarBank.Application/    src/ApiCore/StarBank.Application/
COPY src/ApiCore/StarBank.Infrastructure/ src/ApiCore/StarBank.Infrastructure/
COPY src/ApiCore/StarBank.Api/            src/ApiCore/StarBank.Api/
RUN dotnet publish src/ApiCore/StarBank.Api/StarBank.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Bundle des migrations EF ----------
FROM build AS bundle
ARG EF_VERSION
RUN dotnet tool install --tool-path /outils dotnet-ef --version ${EF_VERSION}
RUN /outils/dotnet-ef migrations bundle \
        --project src/ApiCore/StarBank.Infrastructure \
        --startup-project src/ApiCore/StarBank.Api \
        --context StarBankDbContext \
        --configuration Release \
        --output /migrations/efbundle

# ---------- Migrations : se lance, applique les migrations manquantes, s'arrête ----------
# La chaîne de connexion vient de ConnectionStrings__StarBank, celle d'un rôle propriétaire des tables
# (les déclencheurs du journal d'audit l'exigent). Ce n'est pas le rôle de l'API.
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS migrations
WORKDIR /migrations
COPY --from=bundle /migrations/efbundle .
COPY --from=build /app/appsettings.json .
USER app
ENTRYPOINT ["./efbundle"]

# ---------- API (cible par défaut, donc la dernière) ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS api
WORKDIR /app
COPY --from=build /app .

# Port 80 : le flux 10.10.10.10 -> 10.10.20.20:80 est celui ouvert dans fw-banque. Docker autorise un
# utilisateur non root à écouter sous 1024 dans un conteneur (net.ipv4.ip_unprivileged_port_start=0 par défaut).
ENV ASPNETCORE_HTTP_PORTS=80 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 80

# Utilisateur non root fourni par l'image Microsoft (uid 1654).
USER app
ENTRYPOINT ["dotnet", "StarBank.Api.dll"]
