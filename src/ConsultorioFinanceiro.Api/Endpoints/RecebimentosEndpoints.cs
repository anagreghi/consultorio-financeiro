using System.Linq.Expressions;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class RecebimentosEndpoints
{
    public const int PorPagina = 30;

    private static readonly Expression<Func<Recebimento, RecebimentoResponse>> Resposta = r => new RecebimentoResponse(
        r.Id, r.Data, r.ValorCentavos, r.Forma, r.PacienteId, r.Paciente == null ? null : r.Paciente.Nome, r.Convenio,
        r.Alocacoes.Sum(a => a.ValorCentavos), r.Alocacoes.Count);

    public static void MapRecebimentos(this IEndpointRouteBuilder app)
    {
        var recebimentos = app.MapGroup("/api/recebimentos").WithTags("Recebimentos");
        recebimentos.MapPost("/buscar", Buscar).WithSummary("Recebimentos pelo mês em que o dinheiro entrou, com totais");
        recebimentos.MapGet("/{id:int}", Ver).WithSummary("Um recebimento e as cobranças que ele pagou");
        recebimentos.MapPost("/", Registrar).WithSummary("Registra um recebimento e o aplica em uma ou mais cobranças. A sobra vira crédito");
        recebimentos.MapPost("/usar-credito", UsarCredito).WithSummary("Aplica o crédito existente em cobranças, do mais antigo para o mais novo");
        recebimentos.MapDelete("/{id:int}/alocacoes/{alocacaoId:int}", DesfazerAlocacao).Exclusao("alocacao").WithSummary("Desfaz a aplicação em uma cobrança. O valor volta a ser crédito");
        recebimentos.MapDelete("/{id:int}", Excluir).Exclusao("recebimento").WithSummary("Exclui o recebimento. As cobranças voltam a ficar em aberto");
    }

    internal static IQueryable<Recebimento> Do(this IQueryable<Recebimento> recebimentos, PagadorRequest pagador) =>
        pagador.Convenio is { } convenio
            ? recebimentos.Where(r => r.Convenio == convenio)
            : recebimentos.Where(r => r.PacienteId == pagador.PacienteId);

    private static async Task<Ok<BuscaDeRecebimentosResponse>> Buscar(
        BuscarRecebimentosRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var consulta = db.Recebimentos.AsNoTracking();
        if (pedido.Mes is { } mes)
        {
            var inicio = RegrasDeCobranca.Competencia(mes);
            var fim = inicio.AddMonths(1);
            consulta = consulta.Where(r => r.Data >= inicio && r.Data < fim);
        }
        if (pedido.PacienteId is { } paciente)
            consulta = consulta.Where(r => r.PacienteId == paciente);
        if (pedido.Convenio is { } convenio)
            consulta = consulta.Where(r => r.Convenio == convenio);

        var totais = await consulta
            .Select(r => new { r.ValorCentavos, Aplicado = r.Alocacoes.Sum(a => a.ValorCentavos) })
            .GroupBy(_ => 1).Select(g => new
            {
                Total = g.Count(),
                Valor = g.Sum(r => r.ValorCentavos),
                Aplicado = g.Sum(r => r.Aplicado),
            }).SingleOrDefaultAsync(ct);
        var itens = await consulta.OrderByDescending(r => r.Data).ThenByDescending(r => r.Id)
            .Skip((pedido.Pagina - 1) * PorPagina).Take(PorPagina).Select(Resposta).ToListAsync(ct);

        var total = totais?.Total ?? 0;
        return TypedResults.Ok(new BuscaDeRecebimentosResponse(
            new(itens, total, pedido.Pagina, Math.Max(1, (total + PorPagina - 1) / PorPagina)),
            totais?.Valor ?? 0, (totais?.Valor ?? 0) - (totais?.Aplicado ?? 0)));
    }

    private static async Task<Results<Ok<RecebimentoDetalheResponse>, ProblemHttpResult>> Ver(
        int id, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if (await db.Recebimentos.AsNoTracking().Where(r => r.Id == id).Select(Resposta).SingleOrDefaultAsync(ct) is not { } recebimento)
            return NaoEncontrado();
        var alocacoes = await db.Alocacoes.AsNoTracking().Where(a => a.RecebimentoId == id).ToListAsync(ct);
        var cobrancas = await db.Cobrancas.Where(c => c.Alocacoes.Any(a => a.RecebimentoId == id)).LerAsync(calendario.Hoje, ct);
        return TypedResults.Ok(new RecebimentoDetalheResponse(recebimento,
            [.. from c in cobrancas
                join a in alocacoes on c.Id equals a.CobrancaId
                orderby c.Competencia, c.SessaoData ?? c.Vencimento, c.Id
                select new AlocacaoResponse(a.Id, a.ValorCentavos, c)]));
    }

    private static async Task<Results<Created<RecebimentoResponse>, ValidationProblem>> Registrar(
        RecebimentoRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if (pedido.Data > calendario.Hoje)
            return Respostas.Invalido(nameof(pedido.Data), "A data do recebimento não pode ser no futuro.");
        if (pedido.Data < CobrancasEndpoints.PrimeiraData)
            return Respostas.Invalido(nameof(pedido.Data), "Confira o ano da data.");
        if (pedido.Alocacoes.Sum(a => a.ValorCentavos) > pedido.ValorCentavos)
            return Respostas.Invalido(nameof(pedido.Alocacoes), "O total aplicado nas cobranças passa do valor recebido.");

        await using var transacao = await db.Database.BeginTransactionAsync(ct); // saldo conferido e gravado sem ninguém no meio
        if (pedido.PacienteId is { } paciente && !await db.Pacientes.AnyAsync(p => p.Id == paciente, ct))
            return Respostas.Invalido(nameof(pedido.PacienteId), "Paciente não encontrado.");
        if (await ConferirAsync(pedido, db, ct) is { } erro)
            return erro;

        var recebimento = new Recebimento
        {
            Data = pedido.Data!.Value,
            ValorCentavos = pedido.ValorCentavos!.Value,
            Forma = pedido.Forma,
            PacienteId = pedido.PacienteId,
            Convenio = pedido.Convenio,
        };
        recebimento.Alocacoes.AddRange(pedido.Alocacoes.Select(a => new Alocacao { CobrancaId = a.CobrancaId, ValorCentavos = a.ValorCentavos }));
        db.Recebimentos.Add(recebimento);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return TypedResults.Created($"/api/recebimentos/{recebimento.Id}",
            await db.Recebimentos.AsNoTracking().Where(r => r.Id == recebimento.Id).Select(Resposta).SingleAsync(ct));
    }

    private static async Task<Results<NoContent, ValidationProblem>> UsarCredito(
        UsarCreditoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (pedido.Alocacoes.Count == 0)
            return Respostas.Invalido(nameof(pedido.Alocacoes), "Escolha ao menos uma cobrança.");

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        if (await ConferirAsync(pedido, db, ct) is { } erro)
            return erro;
        var comSobra = await db.Recebimentos.Do(pedido).Include(r => r.Alocacoes)
            .Where(r => r.Alocacoes.Sum(a => a.ValorCentavos) < r.ValorCentavos)
            .OrderBy(r => r.Data).ThenBy(r => r.Id).ToListAsync(ct);
        var sobras = comSobra.ConvertAll(r => r.ValorCentavos - r.Alocacoes.Sum(a => a.ValorCentavos));
        if (pedido.Alocacoes.Sum(a => a.ValorCentavos) > sobras.Sum())
            return Respostas.Invalido(nameof(pedido.Alocacoes), "O total aplicado nas cobranças passa do crédito disponível.");

        foreach (var pedida in pedido.Alocacoes)
        {
            var partes = Rateio.Distribuir(pedida.ValorCentavos, sobras);
            for (var i = 0; i < partes.Count; i++)
            {
                if (partes[i] == 0)
                    continue;
                sobras[i] -= partes[i];
                if (comSobra[i].Alocacoes.Find(a => a.CobrancaId == pedida.CobrancaId) is { } existente)
                    existente.ValorCentavos += partes[i];
                else
                    comSobra[i].Alocacoes.Add(new() { CobrancaId = pedida.CobrancaId, ValorCentavos = partes[i] });
            }
        }
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DesfazerAlocacao(
        int id, int alocacaoId, FinanceiroDbContext db, CancellationToken ct) =>
        await db.Alocacoes.Where(a => a.Id == alocacaoId && a.RecebimentoId == id).ExecuteDeleteAsync(ct) > 0
            ? TypedResults.NoContent() : NaoEncontrado();

    private static async Task<Results<NoContent, ProblemHttpResult>> Excluir(int id, FinanceiroDbContext db, CancellationToken ct) =>
        await db.Recebimentos.Where(r => r.Id == id).ExecuteDeleteAsync(ct) > 0 ? TypedResults.NoContent() : NaoEncontrado();

    /// <summary>Cada cobrança precisa ser de quem pagou e ter saldo para o valor aplicado.</summary>
    private static async Task<ValidationProblem?> ConferirAsync(UsarCreditoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var ids = pedido.Alocacoes.ConvertAll(a => a.CobrancaId);
        var saldos = await db.Cobrancas.Do(pedido).Where(c => ids.Contains(c.Id))
            .Select(c => new { c.Id, Saldo = c.ValorCentavos - c.Alocacoes.Sum(a => a.ValorCentavos) })
            .ToDictionaryAsync(c => c.Id, c => c.Saldo, ct);
        if (saldos.Count != ids.Count)
            return Respostas.Invalido(nameof(pedido.Alocacoes), "Uma das cobranças não é deste pagador ou não existe mais.");
        return pedido.Alocacoes.Exists(a => a.ValorCentavos > saldos[a.CobrancaId])
            ? Respostas.Invalido(nameof(pedido.Alocacoes), "O valor aplicado passa do saldo de uma das cobranças.")
            : null;
    }

    private static ProblemHttpResult NaoEncontrado() => Respostas.NaoEncontrado("Recebimento não encontrado.");
}
