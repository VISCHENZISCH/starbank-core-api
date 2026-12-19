using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Administration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Libelle",
                table: "JournauxAudit",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Recherche",
                table: "JournauxAudit",
                type: "character varying(700)",
                maxLength: 700,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "Sensible",
                table: "JournauxAudit",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Lignes existantes : Libelle reprend l'action (le classement fin s'applique aux nouvelles entrées) ;
            // Sensible suit les actions sensibles, les refus 403 et 429 et les échecs de connexion et de second facteur (401) ;
            // Recherche = login, action, libellé, ressource et adresse IP en minuscules sans accents
            // (même table d'accents que la migration Guichet, sans dépendre de l'extension unaccent).
            migrationBuilder.Sql("UPDATE \"JournauxAudit\" SET \"Libelle\" = \"Action\";");

            migrationBuilder.Sql(
                "UPDATE \"JournauxAudit\" SET \"Sensible\" = (\"Action\" IN ('POST api/auth/mot-de-passe', 'POST api/employes', 'POST api/employes/{id:guid}/desactiver', 'POST api/employes/{id:guid}/reactiver', 'PUT api/employes/{id:guid}/role', 'PUT api/clients/{id:guid}/piece', 'POST api/employes/{id:guid}/reinitialiser-mot-de-passe', 'POST api/employes/{id:guid}/reinitialiser-second-facteur', 'POST api/comptes/{id:guid}/bloquer', 'POST api/comptes/{id:guid}/debloquer', 'POST api/transactions/{id:guid}/valider', 'POST api/transactions/{id:guid}/rejeter', 'POST api/guichet/caisse/cloturer', 'POST api/admin/employes/{id:guid}/revoquer-sessions', 'POST api/admin/sessions/{id:guid}/fermer', 'GET api/admin/audit/export') " +
                "OR \"Resultat\" IN ('403', '429') " +
                "OR (\"Resultat\" = '401' AND \"Action\" IN ('POST api/auth/connexion', 'POST api/auth/second-facteur')));");

            migrationBuilder.Sql(
                "UPDATE \"JournauxAudit\" AS j SET \"Recherche\" = btrim(translate(lower(concat_ws(' ', " +
                "(SELECT e.\"Login\" FROM \"Employes\" AS e WHERE e.\"Id\" = j.\"EmployeId\"), " +
                "j.\"Action\", j.\"Libelle\", j.\"Ressource\", j.\"AdresseIp\")), " +
                "'àâäáãåçéèêëíìîïñóòôöõúùûüýÿÀÂÄÁÃÅÇÉÈÊËÍÌÎÏÑÓÒÔÖÕÚÙÛÜÝŸ', 'aaaaaaceeeeiiiinooooouuuuyyaaaaaaceeeeiiiinooooouuuuyy'));");

            migrationBuilder.AddColumn<string>(
                name: "DerniereAdresseIp",
                table: "Employes",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdresseIp = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                    OuverteLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DerniereActivite = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpireLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FermeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Fermeture = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessions_Employes_EmployeId",
                        column: x => x.EmployeId,
                        principalTable: "Employes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_EmployeId",
                table: "Sessions",
                column: "EmployeId");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_FermeeLe_ExpireLe",
                table: "Sessions",
                columns: new[] { "FermeeLe", "ExpireLe" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropColumn(
                name: "Libelle",
                table: "JournauxAudit");

            migrationBuilder.DropColumn(
                name: "Recherche",
                table: "JournauxAudit");

            migrationBuilder.DropColumn(
                name: "Sensible",
                table: "JournauxAudit");

            migrationBuilder.DropColumn(
                name: "DerniereAdresseIp",
                table: "Employes");
        }
    }
}
