using ConsultorioFinanceiro.Api.Acesso;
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
        valores.MapDelete("/{id:int}", Desfazer).Exclusao("valor").WithSummary("Desfaz o reajuste mais recente de um tipo de atendimento");
        valores.MapGet("/vencimentos", ListarVencimentos).WithSummary("Dia em que cada convênio costuma pagar");
        valores.MapPut("/vencimentos/{convenio}", MudarVencimento).WithSummary("Muda o dia para as próximas sessões. As já registradas não mudam");
    }

    private static async Task<Ok<List<VencimentoDoConvenioResponse>>> ListarVencimentos(FinanceiroDbContext db, CancellationToken ct)
    {
        var dias = await db.VencimentosDeConvenio.AsNoTracking().ToDictionaryAsync(v => v.Convenio, v => v.Dia, ct);
        return TypedResults.Ok(Enum.GetValues<Modalidade>().Where(m => m.EhConvenio())
            .Select(m => new VencimentoDoConvenioResponse(m, dias.GetValueOrDefault(m))).ToList());
    }

    private static async Task<Results<Ok<VencimentoDoConvenioResponse>, ProblemHttpResult>> MudarVencimento(
        Modalidade convenio, DiaDeVencimentoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (!convenio.EhConvenio())
            return Respostas.NaoEncontrado("Convênio não encontrado.");
        if (await db.VencimentosDeConvenio.FindAsync([convenio], ct) is { } existente)
            existente.Dia = pedido.Dia;
        else
            db.VencimentosDeConvenio.Add(new() { Convenio = convenio, Dia = pedido.Dia });
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(new VencimentoDoConvenioResponse(convenio, pedido.Dia));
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
            return Respostas.Conflito("Só o reajuste mais recente pode ser desfeito.");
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
