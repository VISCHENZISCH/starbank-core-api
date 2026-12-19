using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GuichetCloture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DerniereOperationLe",
                table: "Caisses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EspecesAttenduesCloture",
                table: "Caisses",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Caisses",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DerniereOperationLe",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "EspecesAttenduesCloture",
                table: "Caisses");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Caisses");
        }
    }
}
