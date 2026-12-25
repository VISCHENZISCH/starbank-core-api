using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LienMotDePasse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Email",
                table: "Employes",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LienEmpreinte",
                table: "Employes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LienExpireLe",
                table: "Employes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                table: "Courriels",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "EmployeId",
                table: "Courriels",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employes_LienEmpreinte",
                table: "Employes",
                column: "LienEmpreinte",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Courriels_EmployeId",
                table: "Courriels",
                column: "EmployeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels",
                sql: "num_nonnulls(\"ClientId\", \"EmployeId\") = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_Courriels_Employes_EmployeId",
                table: "Courriels",
                column: "EmployeId",
                principalTable: "Employes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Courriels_Employes_EmployeId",
                table: "Courriels");

            migrationBuilder.DropIndex(
                name: "IX_Employes_LienEmpreinte",
                table: "Employes");

            migrationBuilder.DropIndex(
                name: "IX_Courriels_EmployeId",
                table: "Courriels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Courriels_UnDestinataire",
                table: "Courriels");

            migrationBuilder.DropColumn(
                name: "Email",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "LienEmpreinte",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "LienExpireLe",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "EmployeId",
                table: "Courriels");

            // ClientId redevient obligatoire : les e-mails destinés aux employés n'ont plus leur place.
            migrationBuilder.Sql("DELETE FROM \"Courriels\" WHERE \"ClientId\" IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "ClientId",
                table: "Courriels",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
