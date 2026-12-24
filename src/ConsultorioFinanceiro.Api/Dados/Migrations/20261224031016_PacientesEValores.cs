using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class PacientesEValores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Pacientes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    NomeBusca = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Contato = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Modalidade = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: true),
                    Forma = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    Periodicidade = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    DiaVencimento = table.Column<int>(type: "INTEGER", nullable: true),
                    ContratoAssinado = table.Column<bool>(type: "INTEGER", nullable: false),
                    ContratoData = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Observacoes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Ativo = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pacientes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Regras",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Modalidade = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    BrutoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Percentual = table.Column<long>(type: "INTEGER", nullable: false),
                    VigenteDesde = table.Column<DateOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Regras", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "Regras",
                columns: new[] { "Id", "BrutoCentavos", "Modalidade", "Percentual", "Tipo", "VigenteDesde" },
                values: new object[,]
                {
                    { 1, 10700L, "Cabefi", 800L, "Inicial", new DateOnly(2000, 1, 1) },
                    { 2, 5350L, "Cabefi", 800L, "Regular", new DateOnly(2000, 1, 1) },
                    { 3, 3300L, "Hospitalar", 1000L, "GuiaSimples", new DateOnly(2000, 1, 1) },
                    { 4, 6600L, "Hospitalar", 1000L, "GuiaDupla", new DateOnly(2000, 1, 1) }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_NomeBusca",
                table: "Pacientes",
                column: "NomeBusca");

            migrationBuilder.CreateIndex(
                name: "IX_Regras_Modalidade_Tipo_VigenteDesde",
                table: "Regras",
                columns: new[] { "Modalidade", "Tipo", "VigenteDesde" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pacientes");

            migrationBuilder.DropTable(
                name: "Regras");
        }
    }
}
