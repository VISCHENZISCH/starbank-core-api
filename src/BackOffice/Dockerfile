# syntax=docker/dockerfile:1
#
# Back-office StarBank (intranet-rh, StarLab 10.10.30.10). Contexte de construction : la racine du dépôt.
#   docker build -f src/BackOffice/Dockerfile -t starbank-back-office .
#
# Aucun secret dans l'image. Le back-office n'a ni base ni clé à recevoir : il lui faut l'adresse de l'API Core,
# l'autorité qui a signé son certificat, et un volume sur /donnees.

ARG DOTNET_VERSION=10.0

# ---------- Construction ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src

# Restauration d'abord, à partir des seuls .csproj : la couche reste en cache tant que les dépendances ne changent pas.
COPY src/BackOffice/StarBank.BackOffice/StarBank.BackOffice.csproj                               src/BackOffice/StarBank.BackOffice/
COPY src/BackOffice/StarBank.BackOffice.Commun/StarBank.BackOffice.Commun.csproj                 src/BackOffice/StarBank.BackOffice.Commun/
COPY src/BackOffice/StarBank.BackOffice.Guichet/StarBank.BackOffice.Guichet.csproj               src/BackOffice/StarBank.BackOffice.Guichet/
COPY src/BackOffice/StarBank.BackOffice.Conseil/StarBank.BackOffice.Conseil.csproj               src/BackOffice/StarBank.BackOffice.Conseil/
COPY src/BackOffice/StarBank.BackOffice.Comptabilite/StarBank.BackOffice.Comptabilite.csproj     src/BackOffice/StarBank.BackOffice.Comptabilite/
COPY src/BackOffice/StarBank.BackOffice.RH/StarBank.BackOffice.RH.csproj                         src/BackOffice/StarBank.BackOffice.RH/
COPY src/BackOffice/StarBank.BackOffice.Administration/StarBank.BackOffice.Administration.csproj src/BackOffice/StarBank.BackOffice.Administration/
RUN dotnet restore src/BackOffice/StarBank.BackOffice/StarBank.BackOffice.csproj

# Le code du back-office seulement (les tests sont exclus par Dockerfile.dockerignore).
COPY src/BackOffice/ src/BackOffice/
RUN dotnet publish src/BackOffice/StarBank.BackOffice/StarBank.BackOffice.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# ---------- Back-office ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION}
WORKDIR /app
COPY --from=build /app .

# Seul dossier modifiable : clés des cookies et journaux. Un volume nommé neuf reprend ce propriétaire.
RUN mkdir -p /donnees/cles /donnees/journaux && chown -R app:app /donnees && chmod -R 700 /donnees
VOLUME /donnees

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    BackOffice__DossierCles=/donnees/cles \
    Serilog__WriteTo__1__Args__path=/donnees/journaux/backoffice-.log \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 8080

# Utilisateur non root fourni par l'image Microsoft (uid 1654).
USER app
ENTRYPOINT ["dotnet", "StarBank.BackOffice.dll"]
