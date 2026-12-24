using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Dados;

public sealed class FinanceiroDbContext(DbContextOptions<FinanceiroDbContext> options) : DbContext(options)
{
    public DbSet<Usuaria> Usuarias => Set<Usuaria>();
    public DbSet<Paciente> Pacientes => Set<Paciente>();
    public DbSet<Sessao> Sessoes => Set<Sessao>();
    public DbSet<RegraDeValor> Regras => Set<RegraDeValor>();

    protected override void ConfigureConventions(ModelConfigurationBuilder convencoes)
    {
        // por extenso no banco: mudar a ordem dos enums não muda o significado dos registros
        convencoes.Properties<Modalidade>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<TipoDeAtendimento>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<SituacaoDaSessao>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<SituacaoDaGuia>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<FormaDePagamento>().HaveConversion<string>().HaveMaxLength(30);
        convencoes.Properties<Periodicidade>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Usuaria>(e =>
        {
            // NOCASE: "Ana" e "ana" são o mesmo usuário
            e.Property(u => u.Usuario).HasMaxLength(50).UseCollation("NOCASE");
            e.HasIndex(u => u.Usuario).IsUnique();
            e.Property(u => u.SenhaHash).HasMaxLength(200);
            e.Property(u => u.Selo).HasMaxLength(64);
        });

        model.Entity<Paciente>(e =>
        {
            e.Property(p => p.Nome).HasMaxLength(120);
            e.Property(p => p.NomeBusca).HasMaxLength(120);
            e.HasIndex(p => p.NomeBusca);
            e.Property(p => p.Contato).HasMaxLength(120);
            e.Property(p => p.Observacoes).HasMaxLength(1000);
        });

        model.Entity<Sessao>(e =>
        {
            // paciente com histórico não é apagado
            e.HasOne(s => s.Paciente).WithMany().HasForeignKey(s => s.PacienteId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(s => s.Data);
            e.HasIndex(s => new { s.PacienteId, s.Data });
        });

        model.Entity<RegraDeValor>(e =>
        {
            e.HasIndex(r => new { r.Modalidade, r.Tipo, r.VigenteDesde }).IsUnique();

            var inicio = new DateOnly(2000, 1, 1); // vale para qualquer sessão anterior ao primeiro reajuste
            e.HasData(
                Regra(1, Modalidade.Cabefi, TipoDeAtendimento.Inicial, 107_00, 8_00),
                Regra(2, Modalidade.Cabefi, TipoDeAtendimento.Regular, 53_50, 8_00),
                Regra(3, Modalidade.Hospitalar, TipoDeAtendimento.GuiaSimples, 33_00, 10_00),
                Regra(4, Modalidade.Hospitalar, TipoDeAtendimento.GuiaDupla, 66_00, 10_00));

            RegraDeValor Regra(int id, Modalidade modalidade, TipoDeAtendimento tipo, long bruto, long percentual) => new()
            {
                Id = id,
                Modalidade = modalidade,
                Tipo = tipo,
                BrutoCentavos = bruto,
                Percentual = percentual,
                VigenteDesde = inicio,
            };
        });
    }
}
