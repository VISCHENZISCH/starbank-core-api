using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TelephoneModifie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TelephoneModifieLe",
                table: "Clients",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TelephoneModifieLe",
                table: "Clients");
        }
    }
}
