using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StarBank.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Les codes d'accès en ligne partent par e-mail : le délai de 24 h suit désormais le changement d'adresse e-mail,
    /// et non plus celui du téléphone.
    /// </summary>
    public partial class CourrielModifie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "TelephoneModifieLe",
                table: "Clients",
                newName: "CourrielModifieLe");

            // Les dates déjà enregistrées sont des changements de téléphone : elles ne disent rien de l'adresse e-mail.
            migrationBuilder.Sql("UPDATE \"Clients\" SET \"CourrielModifieLe\" = NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "CourrielModifieLe",
                table: "Clients",
                newName: "TelephoneModifieLe");
        }
    }
}
