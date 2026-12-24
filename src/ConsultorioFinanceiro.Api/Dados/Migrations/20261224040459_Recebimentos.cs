using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class Recebimentos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Avaliacoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PacienteId = table.Column<int>(type: "INTEGER", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Avaliacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Avaliacoes_Pacientes_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "Pacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recebimentos",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Data = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false),
                    Forma = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true),
                    PacienteId = table.Column<int>(type: "INTEGER", nullable: true),
                    Convenio = table.Column<string>(type: "TEXT", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recebimentos", x => x.Id);
                    table.CheckConstraint("CK_Recebimentos_Pagador", "(PacienteId IS NULL) <> (Convenio IS NULL)");
                    table.CheckConstraint("CK_Recebimentos_Valor", "ValorCentavos > 0");
                    table.ForeignKey(
                        name: "FK_Recebimentos_Pacientes_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "Pacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VencimentosDeConvenio",
                columns: table => new
                {
                    Convenio = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Dia = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VencimentosDeConvenio", x => x.Convenio);
                });

            migrationBuilder.CreateTable(
                name: "Cobrancas",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    PacienteId = table.Column<int>(type: "INTEGER", nullable: false),
                    Modalidade = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    SessaoId = table.Column<int>(type: "INTEGER", nullable: true),
                    AvaliacaoId = table.Column<int>(type: "INTEGER", nullable: true),
                    Parcela = table.Column<int>(type: "INTEGER", nullable: true),
                    Competencia = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Vencimento = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Cobrancas", x => x.Id);
                    table.CheckConstraint("CK_Cobrancas_Origem", "(SessaoId IS NULL) <> (AvaliacaoId IS NULL)");
                    table.CheckConstraint("CK_Cobrancas_Valor", "ValorCentavos > 0");
                    table.ForeignKey(
                        name: "FK_Cobrancas_Avaliacoes_AvaliacaoId",
                        column: x => x.AvaliacaoId,
                        principalTable: "Avaliacoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Cobrancas_Pacientes_PacienteId",
                        column: x => x.PacienteId,
                        principalTable: "Pacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Cobrancas_Sessoes_SessaoId",
                        column: x => x.SessaoId,
                        principalTable: "Sessoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Alocacoes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RecebimentoId = table.Column<int>(type: "INTEGER", nullable: false),
                    CobrancaId = table.Column<int>(type: "INTEGER", nullable: false),
                    ValorCentavos = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alocacoes", x => x.Id);
                    table.CheckConstraint("CK_Alocacoes_Valor", "ValorCentavos > 0");
                    table.ForeignKey(
                        name: "FK_Alocacoes_Cobrancas_CobrancaId",
                        column: x => x.CobrancaId,
                        principalTable: "Cobrancas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Alocacoes_Recebimentos_RecebimentoId",
                        column: x => x.RecebimentoId,
                        principalTable: "Recebimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alocacoes_CobrancaId",
                table: "Alocacoes",
                column: "CobrancaId");

            migrationBuilder.CreateIndex(
                name: "IX_Alocacoes_RecebimentoId_CobrancaId",
                table: "Alocacoes",
                columns: new[] { "RecebimentoId", "CobrancaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Avaliacoes_PacienteId",
                table: "Avaliacoes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_AvaliacaoId",
                table: "Cobrancas",
                column: "AvaliacaoId");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_Competencia",
                table: "Cobrancas",
                column: "Competencia");

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_PacienteId_Vencimento",
                table: "Cobrancas",
                columns: new[] { "PacienteId", "Vencimento" });

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_SessaoId",
                table: "Cobrancas",
                column: "SessaoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Cobrancas_Vencimento",
                table: "Cobrancas",
                column: "Vencimento");

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_Data",
                table: "Recebimentos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_Recebimentos_PacienteId",
                table: "Recebimentos",
                column: "PacienteId");

            // as sessões já registradas ganham a cobrança, com o mesmo vencimento de RegrasDeCobranca
            migrationBuilder.Sql("""
                INSERT INTO Cobrancas (PacienteId, Modalidade, SessaoId, Competencia, Vencimento, ValorCentavos)
                SELECT s.PacienteId, s.Modalidade, s.Id, date(s.Data, 'start of month'),
                    CASE
                        WHEN s.Modalidade IN ('Cabefi', 'Hospitalar') THEN date(s.Data, 'start of month', '+2 months', '-1 day')
                        WHEN p.Periodicidade = 'PorSessao' THEN s.Data
                        WHEN p.Periodicidade = 'Semanal' THEN date(s.Data, '+7 days')
                        WHEN p.Periodicidade = 'Quinzenal' THEN date(s.Data, '+15 days')
                        ELSE min(date(s.Data, 'start of month', '+1 month', '+' || (coalesce(p.DiaVencimento, 31) - 1) || ' days'),
                                 date(s.Data, 'start of month', '+2 months', '-1 day'))
                    END,
                    s.LiquidoCentavos
                FROM Sessoes s JOIN Pacientes p ON p.Id = s.PacienteId
                WHERE s.LiquidoCentavos > 0
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alocacoes");

            migrationBuilder.DropTable(
                name: "VencimentosDeConvenio");

            migrationBuilder.DropTable(
                name: "Cobrancas");

            migrationBuilder.DropTable(
                name: "Recebimentos");

            migrationBuilder.DropTable(
                name: "Avaliacoes");
        }
    }
}
