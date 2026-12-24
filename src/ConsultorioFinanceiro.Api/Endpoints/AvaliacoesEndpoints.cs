using ConsultorioFinanceiro.Api.Acesso;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Endpoints;

public static class AvaliacoesEndpoints
{
    public static void MapAvaliacoes(this IEndpointRouteBuilder app)
    {
        var avaliacoes = app.MapGroup("/api/avaliacoes").WithTags("Avaliações");
        avaliacoes.MapGet("/paciente/{pacienteId:int}", DoPaciente).WithSummary("Avaliações do paciente, com entrada, parcelas e saldo");
        avaliacoes.MapPost("/", Contratar).WithSummary("Registra o valor contratado, a entrada e as parcelas");
        avaliacoes.MapPut("/{id:int}", Alterar).WithSummary("Renegocia. Parcela com pagamento só muda de vencimento");
        avaliacoes.MapDelete("/{id:int}", Excluir).Exclusao("avaliacao").WithSummary("Exclui uma avaliação sem pagamentos");
    }

    private static async Task<Ok<List<AvaliacaoResponse>>> DoPaciente(
        int pacienteId, FinanceiroDbContext db, Calendario calendario, CancellationToken ct)
    {
        var avaliacoes = await db.Avaliacoes.AsNoTracking().Where(a => a.PacienteId == pacienteId).OrderByDescending(a => a.Id).ToListAsync(ct);
        var parcelas = (await db.Cobrancas.Where(c => c.Avaliacao!.PacienteId == pacienteId).OrderBy(c => c.Parcela)
            .LerAsync(calendario.Hoje, ct)).ToLookup(c => c.AvaliacaoId);
        return TypedResults.Ok(avaliacoes.ConvertAll(a => new AvaliacaoResponse(a.Id, a.PacienteId, a.ValorCentavos, [.. parcelas[a.Id]])));
    }

    private static async Task<Results<Created, ValidationProblem>> Contratar(
        AvaliacaoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (await db.Pacientes.FindAsync([pedido.PacienteId!.Value], ct) is not { } paciente)
            return Respostas.Invalido(nameof(pedido.PacienteId), "Paciente não encontrado.");
        if (paciente.Modalidade != Modalidade.AvaliacaoNeuropsicologica)
            return Respostas.Invalido(nameof(pedido.PacienteId), "Só pacientes de avaliação neuropsicológica têm entrada e parcelas.");
        if (ConferirDatas(pedido) is { } erro)
            return erro;
        if (pedido.Todas().Any(p => p.Id is not null))
            return Respostas.Invalido(nameof(pedido.Parcelas), "Uma avaliação nova só tem parcelas novas.");

        var avaliacao = new Avaliacao { PacienteId = paciente.Id, ValorCentavos = pedido.ValorCentavos!.Value };
        foreach (var (parcela, numero) in Numeradas(pedido))
            avaliacao.Parcelas.Add(Preencher(Nova(paciente.Id), parcela, numero));
        db.Avaliacoes.Add(avaliacao);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/avaliacoes/paciente/{paciente.Id}");
    }

    private static async Task<Results<NoContent, ValidationProblem, ProblemHttpResult>> Alterar(
        int id, AvaliacaoRequest pedido, FinanceiroDbContext db, CancellationToken ct)
    {
        if (ConferirDatas(pedido) is { } erro)
            return erro;
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        var avaliacao = await db.Avaliacoes.Include(a => a.Parcelas).ThenInclude(p => p.Alocacoes).SingleOrDefaultAsync(a => a.Id == id, ct);
        if (avaliacao is null || avaliacao.PacienteId != pedido.PacienteId)
            return NaoEncontrada();

        var atuais = avaliacao.Parcelas.ToDictionary(p => p.Id);
        var mantidas = pedido.Todas().Where(p => p.Id is not null).Select(p => p.Id!.Value).ToList();
        if (mantidas.Distinct().Count() != mantidas.Count || mantidas.Exists(p => !atuais.ContainsKey(p)))
            return Respostas.Invalido(nameof(pedido.Parcelas), "As parcelas mudaram desde que a tela foi aberta. Recarregue a página.");
        if (atuais.Values.Any(p => p.Recebido > 0 && !mantidas.Contains(p.Id))
            || pedido.Todas().Any(p => p.Id is { } mantida && atuais[mantida].Recebido > 0 && atuais[mantida].ValorCentavos != p.ValorCentavos))
            return Respostas.Conflito("Uma parcela com pagamento não pode mudar de valor nem ser retirada. Desfaça o pagamento antes.");

        avaliacao.ValorCentavos = pedido.ValorCentavos!.Value;
        db.Cobrancas.RemoveRange(atuais.Values.Where(p => !mantidas.Contains(p.Id)));
        foreach (var (parcela, numero) in Numeradas(pedido))
        {
            if (parcela.Id is { } mantida)
                Preencher(atuais[mantida], parcela, numero);
            else
                avaliacao.Parcelas.Add(Preencher(Nova(avaliacao.PacienteId), parcela, numero));
        }
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Excluir(int id, FinanceiroDbContext db, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        if (await db.Alocacoes.AnyAsync(a => a.Cobranca!.AvaliacaoId == id, ct))
            return Respostas.Conflito("Esta avaliação já tem pagamento. Desfaça o pagamento antes de excluir.");
        var excluidas = await db.Avaliacoes.Where(a => a.Id == id).ExecuteDeleteAsync(ct); // as parcelas saem junto
        await transacao.CommitAsync(ct);
        return excluidas > 0 ? TypedResults.NoContent() : NaoEncontrada();
    }

    private static ValidationProblem? ConferirDatas(AvaliacaoRequest pedido) =>
        pedido.Todas().Any(p => p.Vencimento < CobrancasEndpoints.PrimeiraData)
            ? Respostas.Invalido(nameof(pedido.Parcelas), "Confira o ano dos vencimentos.")
            : null;

    private static IEnumerable<(ParcelaRequest Parcela, int Numero)> Numeradas(AvaliacaoRequest pedido) =>
        pedido.Todas().Select((p, i) => (p, pedido.Entrada is null ? i + 1 : i));

    private static Cobranca Nova(int pacienteId) => new() { PacienteId = pacienteId, Modalidade = Modalidade.AvaliacaoNeuropsicologica };

    private static Cobranca Preencher(Cobranca cobranca, ParcelaRequest parcela, int numero)
    {
        cobranca.Parcela = numero;
        cobranca.ValorCentavos = parcela.ValorCentavos!.Value;
        cobranca.Vencimento = parcela.Vencimento!.Value;
        cobranca.Competencia = RegrasDeCobranca.Competencia(cobranca.Vencimento); // a parcela entra no mês em que vence
        return cobranca;
    }

    private static ProblemHttpResult NaoEncontrada() => Respostas.NaoEncontrado("Avaliação não encontrada.");
}
