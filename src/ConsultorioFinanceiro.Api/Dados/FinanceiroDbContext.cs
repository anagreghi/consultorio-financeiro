using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Dados;

public sealed class FinanceiroDbContext(DbContextOptions<FinanceiroDbContext> options) : DbContext(options)
{
    public DbSet<Usuaria> Usuarias => Set<Usuaria>();
    public DbSet<Passkey> Passkeys => Set<Passkey>();
    public DbSet<EventoDeSeguranca> EventosDeSeguranca => Set<EventoDeSeguranca>();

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
    }
}
