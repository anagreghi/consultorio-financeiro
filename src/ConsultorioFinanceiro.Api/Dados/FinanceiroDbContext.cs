using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Dados;

public sealed class FinanceiroDbContext(DbContextOptions<FinanceiroDbContext> options) : DbContext(options)
{
    public DbSet<Usuaria> Usuarias => Set<Usuaria>();
    public DbSet<Passkey> Passkeys => Set<Passkey>();
    public DbSet<EventoDeSeguranca> EventosDeSeguranca => Set<EventoDeSeguranca>();
    public DbSet<Paciente> Pacientes => Set<Paciente>();
    public DbSet<Sessao> Sessoes => Set<Sessao>();
    public DbSet<Cobranca> Cobrancas => Set<Cobranca>();
    public DbSet<Avaliacao> Avaliacoes => Set<Avaliacao>();
    public DbSet<Recebimento> Recebimentos => Set<Recebimento>();
    public DbSet<Alocacao> Alocacoes => Set<Alocacao>();
    public DbSet<VencimentoDeConvenio> VencimentosDeConvenio => Set<VencimentoDeConvenio>();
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
            e.Property(u => u.IdWebAuthn).HasMaxLength(64);
            e.HasIndex(u => u.IdWebAuthn).IsUnique();
        });

        model.Entity<Passkey>(e =>
        {
            e.ToTable("Passkeys");
            e.Property(p => p.Nome).HasMaxLength(RegrasDePasskey.TamanhoDoNome);
            e.Property(p => p.IdDaCredencial).HasMaxLength(1023);
            e.HasIndex(p => p.IdDaCredencial).IsUnique();
            e.Property(p => p.Transportes).HasMaxLength(100);
            e.HasOne(p => p.Usuaria).WithMany(u => u.Passkeys).HasForeignKey(p => p.UsuariaId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<EventoDeSeguranca>(e =>
        {
            e.ToTable("EventosDeSeguranca");
            e.HasIndex(x => x.Sequencia).IsUnique();
            e.HasIndex(x => x.HashAnterior).IsUnique(); // a corrente não pode ter bifurcação
            e.Property(x => x.Tipo).HasMaxLength(40);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.Detalhe).HasMaxLength(100);
            e.Property(x => x.HashAnterior).HasMaxLength(64);
            e.Property(x => x.Hash).HasMaxLength(64);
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

        model.Entity<Cobranca>(e =>
        {
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Cobrancas_Origem", "(SessaoId IS NULL) <> (AvaliacaoId IS NULL)");
                t.HasCheckConstraint("CK_Cobrancas_Valor", "ValorCentavos > 0");
            });
            e.Ignore(c => c.Recebido);
            e.HasOne(c => c.Paciente).WithMany().HasForeignKey(c => c.PacienteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Sessao).WithOne(s => s.Cobranca).HasForeignKey<Cobranca>(c => c.SessaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(c => c.Avaliacao).WithMany(a => a.Parcelas).HasForeignKey(c => c.AvaliacaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => c.Competencia);
            e.HasIndex(c => c.Vencimento);
            e.HasIndex(c => new { c.PacienteId, c.Vencimento });
        });

        model.Entity<Avaliacao>(e =>
            e.HasOne(a => a.Paciente).WithMany().HasForeignKey(a => a.PacienteId).OnDelete(DeleteBehavior.Restrict));

        model.Entity<Recebimento>(e =>
        {
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Recebimentos_Pagador", "(PacienteId IS NULL) <> (Convenio IS NULL)");
                t.HasCheckConstraint("CK_Recebimentos_Valor", "ValorCentavos > 0");
            });
            e.HasOne(r => r.Paciente).WithMany().HasForeignKey(r => r.PacienteId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(r => r.Data);
        });

        model.Entity<Alocacao>(e =>
        {
            e.ToTable(t => t.HasCheckConstraint("CK_Alocacoes_Valor", "ValorCentavos > 0"));
            e.HasOne(a => a.Recebimento).WithMany(r => r.Alocacoes).HasForeignKey(a => a.RecebimentoId).OnDelete(DeleteBehavior.Cascade);
            // o próprio banco impede apagar uma cobrança com pagamento
            e.HasOne(a => a.Cobranca).WithMany(c => c.Alocacoes).HasForeignKey(a => a.CobrancaId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(a => new { a.RecebimentoId, a.CobrancaId }).IsUnique();
        });

        model.Entity<VencimentoDeConvenio>().HasKey(v => v.Convenio);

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
