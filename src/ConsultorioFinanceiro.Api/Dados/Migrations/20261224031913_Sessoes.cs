using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Sessoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Sessoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PacienteId = table.Column<int>(type: "INTEGER", nullable: false),
                    Data = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Modalidade = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    Situacao = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Guia = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Percentual = table.Column<long>(type: "INTEGER", nullable: false),
                    BrutoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    DescontoCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    LiquidoCentavos = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Sessoes_Pacientes_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "Pacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_Data",
                table: "Sessoes",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_Sessoes_PacienteId_Data",
                table: "Sessoes",
                columns: new[] { "PacienteId", "Data" });

            // o valor da avaliação é contratado à parte; o que estava no cadastro contaria em dobro
            migrationBuilder.Sql("UPDATE Pacientes SET ValorCentavos = NULL WHERE Modalidade = 'AvaliacaoNeuropsicologica'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sessoes");
        }
    }
}
