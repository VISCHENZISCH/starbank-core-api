using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SecondFacteurEtSuiviEmployes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Motif",
                table: "JournauxAudit",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CleCreation",
                table: "Employes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreeLe",
                table: "Employes",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<DateTime>(
                name: "DerniereConnexion",
                table: "Employes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EchecsSecondFacteur",
                table: "Employes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "SecondFacteurActif",
                table: "Employes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "SecondFacteurDernierPas",
                table: "Employes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "SecondFacteurSecret",
                table: "Employes",
                type: "bytea",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employes_CleCreation",
                table: "Employes",
                column: "CleCreation",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Employes_CleCreation",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "Motif",
                table: "JournauxAudit");

            migrationBuilder.DropColumn(
                name: "CleCreation",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "CreeLe",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "DerniereConnexion",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "EchecsSecondFacteur",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "SecondFacteurActif",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "SecondFacteurDernierPas",
                table: "Employes");

            migrationBuilder.DropColumn(
                name: "SecondFacteurSecret",
                table: "Employes");
        }
    }
}
