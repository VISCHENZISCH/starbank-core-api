using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VerrouillageConnexion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EchecsMotDePasse",
                table: "Employes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "EnrolementAvantLe",
                table: "Employes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerrouilleJusqua",
                table: "Employes",
                type: "timestamp with time zone",
                nullable: true);

            // Comptes déjà en attente d'enrôlement : 72 h à partir de la mise à jour. Pas les administrateurs, que personne
            // d'autre ne pourrait rouvrir (même règle que l'administrateur amorcé).
            migrationBuilder.Sql(
                "UPDATE \"Employes\" SET \"EnrolementAvantLe\" = now() + interval '72 hours' " +
                "WHERE NOT \"SecondFacteurActif\" AND \"Role\" <> 'Administrateur';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EchecsMotDePasse",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "EnrolementAvantLe",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "VerrouilleJusqua",
                table: "Employes");
        }
    }
}
