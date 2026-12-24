using System.Linq.Expressions;
using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class SessoesEndpoints
{
    public const int PorPagina = 30;
    private static readonly DateOnly PrimeiraData = new(2000, 1, 1); // início dos valores dos convênios

    private static readonly Expression<Func<Sessao, SessaoResponse>> Resposta = s => new SessaoResponse(
        s.Id, s.PacienteId, s.Paciente!.Nome, s.Data, s.Modalidade, s.Tipo, s.Situacao, s.Guia,
        s.ValorCentavos, s.Percentual, s.BrutoCentavos, s.DescontoCentavos, s.LiquidoCentavos,
        s.Cobranca == null ? null : s.Cobranca.Id, s.Cobranca == null ? 0 : s.Cobranca.Alocacoes.Sum(a => a.ValorCentavos));

    public static void MapSessoes(this IEndpointRouteBuilder app)
    {
        var sessoes = app.MapGroup("/api/sessoes").WithTags("Sessões");
        sessoes.MapPost("/buscar", Buscar).WithSummary("Sessões por mês e filtros, com os totais do que foi filtrado");
        sessoes.MapGet("/{id:int}", Ver).WithSummary("Uma sessão");
        sessoes.MapPost("/", Registrar).WithSummary("Registra uma sessão e calcula o valor");
        sessoes.MapPut("/{id:int}", Corrigir).WithSummary("Corrige data, tipo, situação ou valor. O paciente não muda");
        sessoes.MapPut("/{id:int}/guia", MudarGuia).WithSummary("Muda a situação da guia do convênio");
        sessoes.MapDelete("/{id:int}", Excluir).Exclusao("sessao").WithSummary("Exclui uma sessão registrada por engano");
    }

    private static async Task<Ok<BuscaDeSessoesResponse>> Buscar(
        BuscarSessoesRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        var consulta = db.Sessoes.AsNoTracking();
        if (pedido.Mes is { } mes)
        {
            var inicio = new DateOnly(mes.Year, mes.Month, 1);
            var fim = inicio.AddMonths(1);
            consulta = consulta.Where(s => s.Data >= inicio && s.Data < fim);
        }
        if (pedido.PacienteId is { } paciente)
            consulta = consulta.Where(s => s.PacienteId == paciente);
        if (pedido.Modalidade is { } modalidade)
            consulta = consulta.Where(s => s.Modalidade == modalidade);
        if (pedido.Situacao is { } situacao)
            consulta = consulta.Where(s => s.Situacao == situacao);
        if (pedido.Guia is { } guia)
            consulta = consulta.Where(s => s.Guia == guia);

        var totais = await consulta.GroupBy(_ => 1).Select(g => new
        {
            Total = g.Count(),
            Atendimentos = g.Count(s => s.Situacao == SituacaoDaSessao.Presenca),
            Bruto = g.Sum(s => s.BrutoCentavos),
            Liquido = g.Sum(s => s.LiquidoCentavos),
        }).SingleOrDefaultAsync(ct);
        var itens = await consulta.OrderByDescending(s => s.Data).ThenByDescending(s => s.Id)
            .Skip((pedido.Pagina - 1) * PorPagina).Take(PorPagina).Select(Resposta).ToListAsync(ct);

        var total = totais?.Total ?? 0;
        return TypedResults.Ok(new BuscaDeSessoesResponse(
            new(itens, total, pedido.Pagina, Math.Max(1, (total + PorPagina - 1) / PorPagina)),
            totais?.Atendimentos ?? 0, totais?.Bruto ?? 0, totais?.Liquido ?? 0));
    }

    private static async Task<Results<Ok<SessaoResponse>, ProblemHttpResult>> Ver(int id, FinanceiroDbContext db, CancellationToken ct) =>
        await LerAsync(id, db, ct) is { } sessao ? TypedResults.Ok(sessao) : NaoEncontrada();

    private static async Task<Results<Created<SessaoResponse>, ValidationProblem>> Registrar(
        SessaoRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        if (await db.Pacientes.FindAsync([pedido.PacienteId!.Value], ct) is not { } paciente)
            return Respostas.Invalido(nameof(pedido.PacienteId), "Paciente não encontrado.");
        if (!paciente.Ativo)
            return Respostas.Invalido(nameof(pedido.PacienteId), "Este paciente está inativo. Reative o cadastro para registrar sessões.");
        if (Conferir(pedido, paciente.Modalidade, calendario) is { } erro)
            return erro;

        var sessao = new Sessao
        {
            PacienteId = paciente.Id,
            Modalidade = paciente.Modalidade,
            Data = pedido.Data!.Value,
            Tipo = pedido.Tipo,
        };
        var (valor, percentual) = paciente.Modalidade.EhConvenio()
            ? await ValorDoConvenioAsync(sessao, db, ct)
            : (pedido.ValorCentavos ?? paciente.ValorCentavos ?? 0, 0);
        sessao.Definir(pedido.Situacao!.Value, SemValorPorSessao(sessao) ? 0 : valor, percentual);
        db.Sessoes.Add(sessao);
        await AjustarCobrancaAsync(sessao, paciente, mudouData: true, db, ct);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/sessoes/{sessao.Id}", await LerAsync(sessao.Id, db, ct));
    }

    private static async Task<Results<Ok<SessaoResponse>, ValidationProblem, ProblemHttpResult>> Corrigir(
        int id, SessaoRequest pedido, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(ct); // ninguém aloca pagamento entre conferir e gravar
        var sessao = await db.Sessoes.Include(s => s.Paciente).Include(s => s.Cobranca!.Alocacoes).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (sessao is null)
            return NaoEncontrada();
        if (sessao.Cobranca?.Recebido > 0)
            return JaPaga();
        if (pedido.PacienteId != sessao.PacienteId)
            return Respostas.Invalido(nameof(pedido.PacienteId), "O paciente da sessão não pode ser trocado. Exclua a sessão e registre de novo.");
        if (Conferir(pedido, sessao.Modalidade, calendario) is { } erro) // a modalidade da época, não a do cadastro de hoje
            return erro;

        var mudouData = sessao.Data != pedido.Data;
        var mudouReferencia = mudouData || sessao.Tipo != pedido.Tipo;
        (sessao.Data, sessao.Tipo) = (pedido.Data!.Value, pedido.Tipo);
        var (valor, percentual) = (sessao.ValorCentavos, sessao.Percentual);
        if (sessao.Modalidade.EhConvenio())
        {
            if (mudouReferencia) // outra data ou outro tipo pode ter outro valor na tabela
                (valor, percentual) = await ValorDoConvenioAsync(sessao, db, ct);
        }
        else if (!SemValorPorSessao(sessao))
        {
            valor = pedido.ValorCentavos ?? valor;
        }
        sessao.Definir(pedido.Situacao!.Value, valor, percentual);
        await AjustarCobrancaAsync(sessao, sessao.Paciente!, mudouData, db, ct);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return TypedResults.Ok((await LerAsync(id, db, ct))!);
    }

    private static async Task<Results<Ok<SessaoResponse>, ValidationProblem, ProblemHttpResult>> MudarGuia(
        int id, GuiaRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Sessoes.FindAsync([id], ct) is not { } sessao)
            return NaoEncontrada();
        if (!RegrasDeSessao.GuiasPossiveis(sessao.Modalidade, sessao.Situacao).Contains(pedido.Guia))
            return Respostas.Invalido(nameof(pedido.Guia), "Esta situação de guia não combina com a sessão.");
        sessao.Guia = pedido.Guia;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok((await LerAsync(id, db, ct))!);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Excluir(int id, FinanceiroDbContext db, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        if (await db.Alocacoes.AnyAsync(a => a.Cobranca!.SessaoId == id, ct))
            return JaPaga();
        var excluidas = await db.Sessoes.Where(s => s.Id == id).ExecuteDeleteAsync(ct); // a cobrança sai junto
        await transacao.CommitAsync(ct);
        return excluidas > 0 ? TypedResults.NoContent() : NaoEncontrada();
    }

    /// <summary>
    /// Cria, atualiza ou retira a cobrança conforme o valor da sessão. Sem mudar a data, mantém o vencimento, que pode
    /// ter sido ajustado à mão.
    /// </summary>
    private static async Task AjustarCobrancaAsync(Sessao sessao, Paciente paciente, bool mudouData, FinanceiroDbContext db, CancellationToken ct)
    {
        if (sessao.LiquidoCentavos == 0)
        {
            if (sessao.Cobranca is { } sobrando)
                db.Cobrancas.Remove(sobrando);
            return;
        }
        var nova = sessao.Cobranca is null;
        var cobranca = sessao.Cobranca ??= new() { PacienteId = sessao.PacienteId, Modalidade = sessao.Modalidade };
        cobranca.ValorCentavos = sessao.LiquidoCentavos;
        cobranca.Competencia = RegrasDeCobranca.Competencia(sessao.Data);
        if (nova || mudouData)
            cobranca.Vencimento = sessao.Modalidade.EhConvenio()
                ? RegrasDeCobranca.Vencimento(sessao.Data, null, (await db.VencimentosDeConvenio.FindAsync([sessao.Modalidade], ct))?.Dia)
                : RegrasDeCobranca.Vencimento(sessao.Data, paciente.Periodicidade, paciente.DiaVencimento);
    }

    private static ValidationProblem? Conferir(SessaoRequest pedido, Modalidade modalidade, Calendario calendario)
    {
        if (pedido.Data > calendario.Hoje)
            return Respostas.Invalido(nameof(pedido.Data), "A data não pode ser no futuro.");
        if (pedido.Data < PrimeiraData)
            return Respostas.Invalido(nameof(pedido.Data), "Confira o ano da data.");
        var tipos = RegrasDeModalidade.TiposDe(modalidade);
        if (tipos.Count > 0 && (pedido.Tipo is not { } tipo || !tipos.Contains(tipo)))
            return Respostas.Invalido(nameof(pedido.Tipo), "Escolha o tipo de atendimento do convênio.");
        if (tipos.Count == 0 && pedido.Tipo is not null)
            return Respostas.Invalido(nameof(pedido.Tipo), "Só os convênios têm tipo de atendimento.");
        return null;
    }

    private static bool SemValorPorSessao(Sessao sessao) => !RegrasDeSessao.TemValorPorSessao(sessao.Modalidade);

    private static async Task<(long Valor, long Percentual)> ValorDoConvenioAsync(Sessao sessao, FinanceiroDbContext db, CancellationToken ct)
    {
        var regras = await db.Regras.AsNoTracking()
            .Where(r => r.Modalidade == sessao.Modalidade && r.Tipo == sessao.Tipo).ToListAsync(ct);
        var regra = Vigencia.Em(sessao.Data, regras, r => r.VigenteDesde)!;
        return (regra.BrutoCentavos, regra.Percentual);
    }

    private static Task<SessaoResponse?> LerAsync(int id, FinanceiroDbContext db, CancellationToken ct) =>
        db.Sessoes.AsNoTracking().Where(s => s.Id == id).Select(Resposta).SingleOrDefaultAsync(ct);

    private static ProblemHttpResult JaPaga() =>
        Respostas.Conflito("Esta sessão já tem pagamento. Desfaça o pagamento antes de corrigir ou excluir.");

    private static ProblemHttpResult NaoEncontrada() => Respostas.NaoEncontrado("Sessão não encontrada.");
}
