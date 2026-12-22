-- Rôles StarBank (propriétaire, API, sauvegarde) dans db-core (10.10.40.10), base « starbank » vide. À lancer une fois, par felix
-- (commandes exactes : README.md, étape 2).
-- Les mots de passe ne sont pas ici : ils se saisissent ensuite avec \password (voir README.md).
--
-- starbank_proprietaire possède la base et les tables : migrations seulement, jamais l'API. Pas superutilisateur.
-- starbank_api lit et écrit les données mais ne possède aucune table : il ne peut pas retirer les déclencheurs
-- qui rendent le journal d'audit en ajout seul.

CREATE ROLE starbank_proprietaire LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE ROLE starbank_api LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;

-- En PostgreSQL 16, le schéma public appartient au propriétaire de la base : le nouveau propriétaire y crée les tables.
ALTER DATABASE starbank OWNER TO starbank_proprietaire;

REVOKE ALL ON DATABASE starbank FROM PUBLIC;
GRANT CONNECT ON DATABASE starbank TO starbank_api;
GRANT USAGE ON SCHEMA public TO starbank_api;

ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO starbank_api;
ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT USAGE, SELECT ON SEQUENCES TO starbank_api;

-- starbank_sauvegarde : lecture seule, pour le pg_dump du serveur de sauvegarde (flux 9, 10.10.50.40).
-- Sans mot de passe tant que ce serveur n'existe pas : il ne peut donc pas encore se connecter.
CREATE ROLE starbank_sauvegarde LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE;
GRANT CONNECT ON DATABASE starbank TO starbank_sauvegarde;
GRANT USAGE ON SCHEMA public TO starbank_sauvegarde;
ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT SELECT ON TABLES TO starbank_sauvegarde;
ALTER DEFAULT PRIVILEGES FOR ROLE starbank_proprietaire IN SCHEMA public
    GRANT SELECT ON SEQUENCES TO starbank_sauvegarde;
