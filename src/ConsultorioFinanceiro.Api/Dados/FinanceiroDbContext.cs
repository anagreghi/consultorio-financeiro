using ConsultorioFinanceiro.Api.Dominio;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Dados;

public sealed class FinanceiroDbContext(DbContextOptions<FinanceiroDbContext> options) : DbContext(options)
{
    public DbSet<Usuaria> Usuarias => Set<Usuaria>();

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
    }
}
