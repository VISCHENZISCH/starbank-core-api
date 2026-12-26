using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClotureParComptable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClotureeParId",
                table: "Caisses",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Caisses_ClotureeParId",
                table: "Caisses",
                column: "ClotureeParId");

            migrationBuilder.AddForeignKey(
                name: "FK_Caisses_Employes_ClotureeParId",
                table: "Caisses",
                column: "ClotureeParId",
                principalTable: "Employes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Caisses_Employes_ClotureeParId",
                table: "Caisses");

            migrationBuilder.DropIndex(
                name: "IX_Caisses_ClotureeParId",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "ClotureeParId",
                table: "Caisses");
        }
    }
}
