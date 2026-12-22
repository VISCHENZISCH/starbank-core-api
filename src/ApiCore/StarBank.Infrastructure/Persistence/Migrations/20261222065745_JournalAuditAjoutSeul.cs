using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Journal d'audit en ajout seul : toute modification, suppression ou vidange de JournauxAudit est refusée par la base,
    /// quelle que soit la requête qui la tente (application, injection SQL, console). Seul le propriétaire de la table peut
    /// retirer ces déclencheurs : l'API doit donc tourner avec un rôle qui n'en est pas propriétaire (voir README, Production).
    /// </summary>
    public partial class JournalAuditAjoutSeul : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION journaux_audit_ajout_seul() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'JournauxAudit est en ajout seul : % refusé.', TG_OP
                        USING ERRCODE = 'insufficient_privilege';
                END
                $$;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER journaux_audit_ni_modification_ni_suppression
                    BEFORE UPDATE OR DELETE ON "JournauxAudit"
                    FOR EACH ROW EXECUTE FUNCTION journaux_audit_ajout_seul();
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER journaux_audit_pas_de_vidange
                    BEFORE TRUNCATE ON "JournauxAudit"
                    FOR EACH STATEMENT EXECUTE FUNCTION journaux_audit_ajout_seul();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS journaux_audit_pas_de_vidange ON "JournauxAudit";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS journaux_audit_ni_modification_ni_suppression ON "JournauxAudit";""");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS journaux_audit_ajout_seul();");
        }
    }
}
