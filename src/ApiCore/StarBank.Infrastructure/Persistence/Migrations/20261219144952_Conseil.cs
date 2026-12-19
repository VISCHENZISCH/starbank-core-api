using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Conseil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClientId",
                table: "JournauxAudit",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CleCreation",
                table: "Comptes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DepotInitialAttendu",
                table: "Comptes",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Intitule",
                table: "Comptes",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Justificatif",
                table: "Comptes",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Adresse",
                table: "Clients",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "CleCreation",
                table: "Clients",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DateNaissance",
                table: "Clients",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "IdentiteVerifieeLe",
                table: "Clients",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Rccm",
                table: "Clients",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TelephoneChiffres",
                table: "Clients",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            // Lignes existantes : téléphone réduit à ses chiffres, identité vérifiée à la création pour les clients qui ont déjà une pièce,
            // et journal des fiches rattaché aux clients nommés dans la ressource (/api/clients/{id}...).
            migrationBuilder.Sql("UPDATE \"Clients\" SET \"TelephoneChiffres\" = left(regexp_replace(\"Telephone\", '[^0-9]', '', 'g'), 20);");
            migrationBuilder.Sql("UPDATE \"Clients\" SET \"IdentiteVerifieeLe\" = \"DateCreation\" WHERE \"PieceEmpreinte\" IS NOT NULL;");
            // Motif strict (8-4-4-4-12) sur le chemin en minuscules : un chemin mal formé n'arrête pas la migration sur le cast ::uuid.
            migrationBuilder.Sql(
                "UPDATE \"JournauxAudit\" SET \"ClientId\" = substring(lower(\"Ressource\") from '^/api/clients/([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})')::uuid " +
                "WHERE lower(\"Ressource\") ~ '^/api/clients/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}';");

            migrationBuilder.CreateTable(
                name: "AccesEnLigne",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Etat = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ActiveLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DerniereConnexion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoubleAuthentification = table.Column<bool>(type: "boolean", nullable: false),
                    CodeEmpreinte = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CodeEnvoyeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccesEnLigne", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccesEnLigne_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DemandesAcces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecueLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Canal = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    IdentiteVerifiee = table.Column<bool>(type: "boolean", nullable: false),
                    Statut = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    TraiteeParId = table.Column<Guid>(type: "uuid", nullable: true),
                    TraiteeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Motif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemandesAcces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DemandesAcces_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DemandesAcces_Employes_TraiteeParId",
                        column: x => x.TraiteeParId,
                        principalTable: "Employes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JournauxAudit_ClientId",
                table: "JournauxAudit",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Comptes_CleCreation",
                table: "Comptes",
                column: "CleCreation",
                unique: true,
                filter: "\"CleCreation\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CleCreation",
                table: "Clients",
                column: "CleCreation",
                unique: true,
                filter: "\"CleCreation\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_PieceEmpreinte",
                table: "Clients",
                column: "PieceEmpreinte");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_TelephoneChiffres",
                table: "Clients",
                column: "TelephoneChiffres");

            migrationBuilder.CreateIndex(
                name: "IX_AccesEnLigne_ClientId",
                table: "AccesEnLigne",
                column: "ClientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DemandesAcces_ClientId",
                table: "DemandesAcces",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesAcces_Statut",
                table: "DemandesAcces",
                column: "Statut");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesAcces_ClientId_EnAttente",
                table: "DemandesAcces",
                column: "ClientId",
                unique: true,
                filter: "\"Statut\" = 'EnAttente'");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesAcces_TraiteeParId",
                table: "DemandesAcces",
                column: "TraiteeParId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccesEnLigne");

            migrationBuilder.DropTable(
                name: "DemandesAcces");

            migrationBuilder.DropIndex(
                name: "IX_JournauxAudit_ClientId",
                table: "JournauxAudit");

            migrationBuilder.DropIndex(
                name: "IX_Comptes_CleCreation",
                table: "Comptes");

            migrationBuilder.DropIndex(
                name: "IX_Clients_CleCreation",
                table: "Clients");

            migrationBuilder.DropIndex(
                name: "IX_Clients_PieceEmpreinte",
                table: "Clients");

            migrationBuilder.DropIndex(
                name: "IX_Clients_TelephoneChiffres",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "JournauxAudit");

            migrationBuilder.DropColumn(
                name: "CleCreation",
                table: "Comptes");

            migrationBuilder.DropColumn(
                name: "DepotInitialAttendu",
                table: "Comptes");

            migrationBuilder.DropColumn(
                name: "Intitule",
                table: "Comptes");

            migrationBuilder.DropColumn(
                name: "Justificatif",
                table: "Comptes");

            migrationBuilder.DropColumn(
                name: "Adresse",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "CleCreation",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "DateNaissance",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "IdentiteVerifieeLe",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "Rccm",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "TelephoneChiffres",
                table: "Clients");
        }
    }
}
