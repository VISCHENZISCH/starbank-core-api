using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Guichet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CaisseId",
                table: "Transactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CleIdempotence",
                table: "Transactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotifSaisie",
                table: "Transactions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NomRecherche",
                table: "Clients",
                type: "character varying(201)",
                maxLength: 201,
                nullable: false,
                defaultValue: "");

            // Lignes existantes : prénom et nom en minuscules, sans les accents usuels du français (comme Texte.PourRecherche,
            // sans dépendre de l'extension unaccent ; majuscules accentuées comprises si lower() ne les traite pas) ; les autres sont retirés à la prochaine modification du client.
            migrationBuilder.Sql(
                "UPDATE \"Clients\" SET \"NomRecherche\" = btrim(translate(lower(\"Prenom\" || ' ' || \"Nom\"), " +
                "'àâäáãåçéèêëíìîïñóòôöõúùûüýÿÀÂÄÁÃÅÇÉÈÊËÍÌÎÏÑÓÒÔÖÕÚÙÛÜÝŸ', 'aaaaaaceeeeiiiinooooouuuuyyaaaaaaceeeeiiiinooooouuuuyy'));");

            migrationBuilder.AddColumn<string>(
                name: "PieceEmpreinte",
                table: "Clients",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PieceFin",
                table: "Clients",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "Clients",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Particulier");

            migrationBuilder.AddColumn<string>(
                name: "TypePiece",
                table: "Clients",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Caisses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GuichetierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Jour = table.Column<DateOnly>(type: "date", nullable: false),
                    FondsOuverture = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OuverteLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClotureeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EspecesComptees = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Caisses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Caisses_Employes_GuichetierId",
                        column: x => x.GuichetierId,
                        principalTable: "Employes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_CaisseId",
                table: "Transactions",
                column: "CaisseId");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_CleIdempotence",
                table: "Transactions",
                column: "CleIdempotence",
                unique: true,
                filter: "\"CleIdempotence\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Caisses_GuichetierId_Jour",
                table: "Caisses",
                columns: new[] { "GuichetierId", "Jour" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Transactions_Caisses_CaisseId",
                table: "Transactions",
                column: "CaisseId",
                principalTable: "Caisses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Transactions_Caisses_CaisseId",
                table: "Transactions");

            migrationBuilder.DropTable(
                name: "Caisses");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_CaisseId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_CleIdempotence",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CaisseId",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "CleIdempotence",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "MotifSaisie",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "NomRecherche",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "PieceEmpreinte",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "PieceFin",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "TypePiece",
                table: "Clients");
        }
    }
}
