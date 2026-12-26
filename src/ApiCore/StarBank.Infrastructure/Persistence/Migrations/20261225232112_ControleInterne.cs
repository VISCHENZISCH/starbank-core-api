using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ControleInterne : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EcartExpliqueLe",
                table: "Caisses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EcartExpliqueParId",
                table: "Caisses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EcartMotif",
                table: "Caisses",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ControlesSoldes",
                columns: table => new
                {
                    Jour = table.Column<DateOnly>(type: "date", nullable: false),
                    FaitLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Comptes = table.Column<int>(type: "integer", nullable: false),
                    SoldesFaux = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ControlesSoldes", x => x.Jour);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Caisses_EcartExpliqueParId",
                table: "Caisses",
                column: "EcartExpliqueParId");

            migrationBuilder.AddForeignKey(
                name: "FK_Caisses_Employes_EcartExpliqueParId",
                table: "Caisses",
                column: "EcartExpliqueParId",
                principalTable: "Employes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Caisses_Employes_EcartExpliqueParId",
                table: "Caisses");

            migrationBuilder.DropTable(
                name: "ControlesSoldes");

            migrationBuilder.DropIndex(
                name: "IX_Caisses_EcartExpliqueParId",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "EcartExpliqueLe",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "EcartExpliqueParId",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "EcartMotif",
                table: "Caisses");
        }
    }
}
