using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace StarBank.Portail.Donnees.Migrations
{
    /// <inheritdoc />
    public partial class Creation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identite");

            migrationBuilder.EnsureSchema(
                name: "projection");

            migrationBuilder.EnsureSchema(
                name: "demandes");

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                schema: "identite",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    DerniereConnexion = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DernierCode = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    DernierCodeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: true),
                    SecurityStamp = table.Column<string>(type: "text", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "text", nullable: true),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Clients",
                schema: "projection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NumeroClient = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Civilite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Prenom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Acces = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CodeEmpreinte = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CodeExpireLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clients", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Comptes",
                schema: "projection",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    Intitule = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Solde = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Devise = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Bloque = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Comptes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EssaisActivation",
                schema: "identite",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    CodeEmpreinte = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Essais = table.Column<int>(type: "integer", nullable: false),
                    Utilise = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EssaisActivation", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "Operations",
                schema: "projection",
                columns: table => new
                {
                    TransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Libelle = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Montant = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Operations", x => new { x.TransactionId, x.CompteId });
                });

            migrationBuilder.CreateTable(
                name: "Ouvertures",
                schema: "demandes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Cle = table.Column<Guid>(type: "uuid", nullable: false),
                    Pays = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Civilite = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Prenom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nom = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DateNaissance = table.Column<DateOnly>(type: "date", nullable: false),
                    Courriel = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Telephone = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Ville = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    VersionAccords = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RecueLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReleveeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ouvertures", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Releve",
                schema: "projection",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Le = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Releve", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                schema: "identite",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimType = table.Column<string>(type: "text", nullable: true),
                    ClaimValue = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "identite",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                schema: "identite",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "text", nullable: false),
                    ProviderKey = table.Column<string>(type: "text", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "text", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "identite",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                schema: "identite",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoginProvider = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalSchema: "identite",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                schema: "identite",
                columns: table => new
                {
                    Empreinte = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UtilisateurId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Etape = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreeeLe = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DerniereActivite = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.Empreinte);
                    table.ForeignKey(
                        name: "FK_Sessions_AspNetUsers_UtilisateurId",
                        column: x => x.UtilisateurId,
                        principalSchema: "identite",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                schema: "identite",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                schema: "identite",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                schema: "identite",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_ClientId",
                schema: "identite",
                table: "AspNetUsers",
                column: "ClientId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                schema: "identite",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clients_NumeroClient",
                schema: "projection",
                table: "Clients",
                column: "NumeroClient",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Comptes_ClientId",
                schema: "projection",
                table: "Comptes",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_Operations_CompteId_Date",
                schema: "projection",
                table: "Operations",
                columns: new[] { "CompteId", "Date" });

            // Une civilité inconnue écrite dans la base bloquerait tout le relevé de l'API, qui la lit comme une énumération.
            migrationBuilder.Sql("""ALTER TABLE demandes."Ouvertures" ADD CONSTRAINT "CK_Ouvertures_Civilite" CHECK ("Civilite" IN ('Monsieur', 'Madame'));""");

            migrationBuilder.CreateIndex(
                name: "IX_Ouvertures_Cle",
                schema: "demandes",
                table: "Ouvertures",
                column: "Cle",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ouvertures_Reference",
                schema: "demandes",
                table: "Ouvertures",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ouvertures_ReleveeLe",
                schema: "demandes",
                table: "Ouvertures",
                column: "ReleveeLe");

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_UtilisateurId",
                schema: "identite",
                table: "Sessions",
                column: "UtilisateurId");

            // CoreSync lit trois colonnes des identités, jamais les mots de passe ni les secrets : ce droit porte sur une table
            // précise et ne peut donc pas être posé d'avance avec les autres (deploy/starlab/db-portail-roles.sql).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'portail_core_sync') THEN
                        GRANT SELECT ("ClientId", "DerniereConnexion", "TwoFactorEnabled") ON identite."AspNetUsers" TO portail_core_sync;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AspNetUserClaims",
                schema: "identite");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins",
                schema: "identite");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens",
                schema: "identite");

            migrationBuilder.DropTable(
                name: "Clients",
                schema: "projection");

            migrationBuilder.DropTable(
                name: "Comptes",
                schema: "projection");

            migrationBuilder.DropTable(
                name: "EssaisActivation",
                schema: "identite");

            migrationBuilder.DropTable(
                name: "Operations",
                schema: "projection");

            migrationBuilder.DropTable(
                name: "Ouvertures",
                schema: "demandes");

            migrationBuilder.DropTable(
                name: "Releve",
                schema: "projection");

            migrationBuilder.DropTable(
                name: "Sessions",
                schema: "identite");

            migrationBuilder.DropTable(
                name: "AspNetUsers",
                schema: "identite");
        }
    }
}
