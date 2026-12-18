using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DecisionsTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "MotifRejet",
                table: "Transactions",
                newName: "MotifDecision");

            migrationBuilder.AddColumn<DateTime>(
                name: "DecideLe",
                table: "Transactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DecideParId",
                table: "Transactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_DecideLe",
                table: "Transactions",
                column: "DecideLe");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_DecideParId",
                table: "Transactions",
                column: "DecideParId");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_Statut",
                table: "Transactions",
                column: "Statut");

            migrationBuilder.AddForeignKey(
                name: "FK_Transactions_Employes_DecideParId",
                table: "Transactions",
                column: "DecideParId",
                principalTable: "Employes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Transactions_Employes_DecideParId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_DecideLe",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_DecideParId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_Statut",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "DecideLe",
                table: "Transactions");

            migrationBuilder.DropColumn(
                name: "DecideParId",
                table: "Transactions");

            migrationBuilder.RenameColumn(
                name: "MotifDecision",
                table: "Transactions",
                newName: "MotifRejet");
        }
    }
}
