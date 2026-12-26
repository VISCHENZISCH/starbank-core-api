# syntax=docker/dockerfile:1
#
# Portail client StarBank (svc-portail, StarLab 10.10.60.10). Contexte de construction : la racine du dépôt.
#   Portail (cible par défaut) :
#     docker build -f src/Portail/Dockerfile -t starbank-portail .
#   Migrations de db-portail, avec le rôle PROPRIÉTAIRE des tables :
#     docker build -f src/Portail/Dockerfile --target migrations -t starbank-portail-migrations .
#
# Aucun secret dans l'image : connexion et clé arrivent par variables d'environnement au lancement.

ARG DOTNET_VERSION=10.0
ARG EF_VERSION=10.0.16

# ---------- Construction ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src
COPY src/Portail/StarBank.Portail/StarBank.Portail.csproj src/Portail/StarBank.Portail/
RUN dotnet restore src/Portail/StarBank.Portail/StarBank.Portail.csproj
COPY src/Portail/StarBank.Portail/ src/Portail/StarBank.Portail/
RUN dotnet publish src/Portail/StarBank.Portail/StarBank.Portail.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Bundle des migrations EF ----------
FROM build AS bundle
ARG EF_VERSION
RUN dotnet tool install --tool-path /outils dotnet-ef --version ${EF_VERSION}
RUN /outils/dotnet-ef migrations bundle \
        --project src/Portail/StarBank.Portail \
        --context PortailDbContext \
        --configuration Release \
        --output /migrations/efbundle

# ---------- Migrations : se lance, applique les migrations manquantes, s'arrête ----------
# La connexion vient de ConnectionStrings__Portail, celle de portail_proprietaire. Ce n'est pas le rôle du portail.
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS migrations
WORKDIR /migrations
COPY --from=bundle /migrations/efbundle .
USER app
ENTRYPOINT ["./efbundle"]

# ---------- Portail (cible par défaut, donc la dernière) ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS portail
WORKDIR /app
COPY --from=build /app .

# Seul dossier modifiable : les clés qui chiffrent la double authentification. Un volume nommé neuf reprend ce propriétaire.
RUN mkdir -p /donnees/cles && chown -R app:app /donnees && chmod -R 700 /donnees
VOLUME /donnees

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    Portail__DossierCles=/donnees/cles \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 8080

# Utilisateur non root fourni par l'image Microsoft (uid 1654).
USER app
ENTRYPOINT ["dotnet", "StarBank.Portail.dll"]
