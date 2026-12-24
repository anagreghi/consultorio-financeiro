using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class ValoresEndpoints
{
    public static void MapValores(this IEndpointRouteBuilder app)
    {
        var valores = app.MapGroup("/api/valores").WithTags("Valores dos convênios");
        valores.MapGet("/", Listar).WithSummary("Valor atual e histórico de cada tipo de atendimento");
        valores.MapPost("/", Reajustar).WithSummary("Registra um valor novo a partir de uma data. O anterior continua no histórico");
        valores.MapDelete("/{id:int}", Desfazer).WithSummary("Desfaz o reajuste mais recente de um tipo de atendimento");
    }

    private static async Task<Ok<List<TabelaDeValorResponse>>> Listar(
        FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var regras = await db.Regras.AsNoTracking().ToListAsync(ct);
        var tabelas =
            from modalidade in Enum.GetValues<Modalidade>()
            from tipo in RegrasDeModalidade.TiposDe(modalidade)
            let doTipo = regras.Where(r => r.Modalidade == modalidade && r.Tipo == tipo).OrderByDescending(r => r.VigenteDesde).ToList()
            select new TabelaDeValorResponse(modalidade, tipo, Vigencia.Em(calendario.Hoje, doTipo, r => r.VigenteDesde)!.Id, [.. doTipo.Select(Resposta)]);
        return TypedResults.Ok(tabelas.ToList());
    }

    private static async Task<Results<Created<ValorResponse>, ValidationProblem>> Reajustar(
        NovoValorRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var ultima = await DoTipo(db, pedido.Modalidade!.Value, pedido.Tipo!.Value).FirstAsync(ct);
        if (pedido.VigenteDesde <= ultima.VigenteDesde)
            return Respostas.Invalido(nameof(pedido.VigenteDesde),
                $"O início precisa ser depois de {ultima.VigenteDesde:dd'/'MM'/'yyyy}, data do valor mais recente.");

        var regra = new RegraDeValor
        {
            Modalidade = ultima.Modalidade,
            Tipo = ultima.Tipo,
            BrutoCentavos = pedido.BrutoCentavos!.Value,
            Percentual = pedido.Percentual!.Value,
            VigenteDesde = pedido.VigenteDesde!.Value,
        };
        db.Regras.Add(regra);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/valores/{regra.Id}", Resposta(regra));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Desfazer(int id, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Regras.FindAsync([id], ct) is not { } regra)
            return Respostas.NaoEncontrado("Valor não encontrado.");
        var doTipo = await DoTipo(db, regra.Modalidade, regra.Tipo).Take(2).ToListAsync(ct);
        if (doTipo.Count < 2 || doTipo[0].Id != id)
            return TypedResults.Problem("Só o reajuste mais recente pode ser desfeito.", statusCode: StatusCodes.Status409Conflict);
        db.Regras.Remove(regra);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static IQueryable<RegraDeValor> DoTipo(FinanceiroDbContext db, Modalidade modalidade, TipoDeAtendimento tipo) =>
        db.Regras.Where(r => r.Modalidade == modalidade && r.Tipo == tipo).OrderByDescending(r => r.VigenteDesde);

    private static ValorResponse Resposta(RegraDeValor r)
    {
        var valor = CalculoDeValor.Calcular(r.BrutoCentavos, r.Percentual);
        return new(r.Id, valor.Bruto, valor.Percentual, valor.Desconto, valor.Liquido, r.VigenteDesde);
    }
}
