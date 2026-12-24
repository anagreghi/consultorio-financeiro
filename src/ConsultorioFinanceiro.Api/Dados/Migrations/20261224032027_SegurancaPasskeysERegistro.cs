using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsultorioFinanceiro.Api.Dados.Migrations
{
    /// <inheritdoc />
    public partial class SegurancaPasskeysERegistro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BloqueadaAteUtc",
                table: "Usuarias",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FalhasSeguidas",
                table: "Usuarias",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<byte[]>(
                name: "IdWebAuthn",
                table: "Usuarias",
                type: "BLOB",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UltimaFalhaUtc",
                table: "Usuarias",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EventosDeSeguranca",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Sequencia = table.Column<long>(type: "INTEGER", nullable: false),
                    OcorridoEmUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Tipo = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    UsuariaId = table.Column<int>(type: "INTEGER", nullable: true),
                    Ip = table.Column<string>(type: "TEXT", maxLength: 45, nullable: true),
                    Detalhe = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    HashAnterior = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Hash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventosDeSeguranca", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Passkeys",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UsuariaId = table.Column<int>(type: "INTEGER", nullable: false),
                    Nome = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    IdDaCredencial = table.Column<byte[]>(type: "BLOB", maxLength: 1023, nullable: false),
                    ChavePublica = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Contador = table.Column<uint>(type: "INTEGER", nullable: false),
                    Transportes = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Sincronizada = table.Column<bool>(type: "INTEGER", nullable: false),
                    CriadaEmUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UsadaEmUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Passkeys", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Passkeys_Usuarias_UsuariaId",
                        column: x => x.UsuariaId,
                        principalTable: "Usuarias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Usuarias_IdWebAuthn",
                table: "Usuarias",
                column: "IdWebAuthn",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventosDeSeguranca_HashAnterior",
                table: "EventosDeSeguranca",
                column: "HashAnterior",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventosDeSeguranca_Sequencia",
                table: "EventosDeSeguranca",
                column: "Sequencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Passkeys_IdDaCredencial",
                table: "Passkeys",
                column: "IdDaCredencial",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Passkeys_UsuariaId",
                table: "Passkeys",
                column: "UsuariaId");

            // registro só-inclusão: o próprio banco recusa alterar ou apagar eventos
            migrationBuilder.Sql("""
                CREATE TRIGGER EventosDeSeguranca_SemAlteracao BEFORE UPDATE ON EventosDeSeguranca
                BEGIN SELECT RAISE(ABORT, 'O registro de segurança não pode ser alterado.'); END;
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER EventosDeSeguranca_SemExclusao BEFORE DELETE ON EventosDeSeguranca
                BEGIN SELECT RAISE(ABORT, 'O registro de segurança não pode ser apagado.'); END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS EventosDeSeguranca_SemAlteracao;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS EventosDeSeguranca_SemExclusao;");

            migrationBuilder.DropTable(
                name: "EventosDeSeguranca");

            migrationBuilder.DropTable(
                name: "Passkeys");

            migrationBuilder.DropIndex(
                name: "IX_Usuarias_IdWebAuthn",
                table: "Usuarias");

            migrationBuilder.DropColumn(
                name: "BloqueadaAteUtc",
                table: "Usuarias");

            migrationBuilder.DropColumn(
                name: "FalhasSeguidas",
                table: "Usuarias");

            migrationBuilder.DropColumn(
                name: "IdWebAuthn",
                table: "Usuarias");

            migrationBuilder.DropColumn(
                name: "UltimaFalhaUtc",
                table: "Usuarias");
        }
    }
}
