-- Rôles et droits de la base « starbank_portail » dans db-portail (10.10.40.20). À lancer une fois, AVANT les migrations
-- du portail, par un superutilisateur connecté à cette base (commandes exactes : PORTAIL.md).
-- Les mots de passe ne sont pas ici : ils se saisissent ensuite avec \password.
--
-- portail_proprietaire  possède la base et les tables : migrations seulement.
-- portail_app           le portail (svc-portail), exposé à Internet : lit la copie des comptes sans pouvoir la modifier.
-- portail_core_sync     l'API : tient la copie à jour et relève les demandes. Ne voit ni mot de passe ni secret des clients.
-- portail_sauvegarde    lecture seule, pour le serveur de sauvegarde. Sans mot de passe : il ne peut pas encore se connecter.

CREATE ROLE portail_proprietaire LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE portail_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE portail_core_sync LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE portail_sauvegarde LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;

ALTER DATABASE starbank_portail OWNER TO portail_proprietaire;
REVOKE ALL ON DATABASE starbank_portail FROM PUBLIC;
GRANT CONNECT ON DATABASE starbank_portail TO portail_app, portail_core_sync, portail_sauvegarde;

-- Créés d'avance pour que les droits ci-dessous s'appliquent aux tables dès leur création par les migrations.
CREATE SCHEMA projection AUTHORIZATION portail_proprietaire;
CREATE SCHEMA identite AUTHORIZATION portail_proprietaire;
CREATE SCHEMA demandes AUTHORIZATION portail_proprietaire;

-- Copie des comptes : l'API écrit, le portail lit.
GRANT USAGE ON SCHEMA projection TO portail_app, portail_core_sync;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire IN SCHEMA projection
    GRANT SELECT ON TABLES TO portail_app;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire IN SCHEMA projection
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO portail_core_sync;

-- Mots de passe, second facteur et sessions : le portail seul. L'API reçoit trois colonnes, dans la première migration.
GRANT USAGE ON SCHEMA identite TO portail_app, portail_core_sync;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire IN SCHEMA identite
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO portail_app;

-- Demandes d'ouverture : le portail dépose, l'API relève puis efface.
GRANT USAGE ON SCHEMA demandes TO portail_app, portail_core_sync;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire IN SCHEMA demandes
    GRANT SELECT, INSERT ON TABLES TO portail_app;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire IN SCHEMA demandes
    GRANT SELECT, UPDATE, DELETE ON TABLES TO portail_core_sync;

-- Sauvegarde : tout lire, dans tous les schémas.
GRANT USAGE ON SCHEMA public, projection, identite, demandes TO portail_sauvegarde;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire GRANT SELECT ON TABLES TO portail_sauvegarde;
ALTER DEFAULT PRIVILEGES FOR ROLE portail_proprietaire GRANT SELECT ON SEQUENCES TO portail_sauvegarde;
