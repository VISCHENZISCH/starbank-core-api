using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CoreSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels");

            migrationBuilder.AddColumn<string>(
                name: "Civilite",
                table: "Clients",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CodeExpireLe",
                table: "AccesEnLigne",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DemandesOuverture",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Pays = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Civilite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Prenom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DateNaissance = table.Column<DateOnly>(type: "date", nullable: true),
                    Email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Telephone = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    VersionAccords = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RecueLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Statut = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    TraiteeParId = table.Column<Guid>(type: "uuid", nullable: true),
                    TraiteeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Motif = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemandesOuverture", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DemandesOuverture_Clients_ClientId",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DemandesOuverture_Employes_TraiteeParId",
                        column: x => x.TraiteeParId,
                        principalTable: "Employes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels",
                sql: "num_nonnulls(\"ClientId\", \"EmployeId\") = CASE WHEN \"Type\" = 'RefusOuverture' THEN 0 ELSE 1 END");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesOuverture_ClientId",
                table: "DemandesOuverture",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesOuverture_RecueLe",
                table: "DemandesOuverture",
                column: "RecueLe",
                filter: "\"Statut\" = 'EnAttente'");

            migrationBuilder.CreateIndex(
                name: "IX_DemandesOuverture_TraiteeParId",
                table: "DemandesOuverture",
                column: "TraiteeParId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemandesOuverture");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels");

            migrationBuilder.DropColumn(
                name: "Civilite",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "CodeExpireLe",
                table: "AccesEnLigne");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels",
                sql: "num_nonnulls(\"ClientId\", \"EmployeId\") = 1");
        }
    }
}
