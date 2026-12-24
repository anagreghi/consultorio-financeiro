using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Usuarias",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Usuario = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, collation: "NOCASE"),
                    SenhaHash = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    DeveTrocarSenha = table.Column<bool>(type: "INTEGER", nullable: false),
                    Selo = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    CriadaEmUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SenhaAlteradaEmUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usuarias", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Usuarias_Usuario",
                table: "Usuarias",
                column: "Usuario",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Usuarias");
        }
    }
}
