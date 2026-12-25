using ConsultorioFinanceiro.Contratos;

namespace ConsultorioFinanceiro.Api.Dominio;

/// <summary>
/// O que há a receber. Nasce de uma sessão ou de uma parcela de avaliação. Pago, parcial e em atraso não são gravados:
/// saem das alocações e do vencimento.
/// </summary>
public sealed class Cobranca
{
    public int Id { get; set; }
    public int PacienteId { get; set; }
    public Paciente? Paciente { get; set; }
    public Modalidade Modalidade { get; set; }

    public int? SessaoId { get; set; }
    public Sessao? Sessao { get; set; }

    public int? AvaliacaoId { get; set; }
    public Avaliacao? Avaliacao { get; set; }

    /// <summary>Ordem na avaliação; 0 é a entrada.</summary>
    public int? Parcela { get; set; }

    /// <summary>Dia 1 do mês a que o valor pertence.</summary>
    public DateOnly Competencia { get; set; }

    public DateOnly Vencimento { get; set; }
    public long ValorCentavos { get; set; }
    public List<Alocacao> Alocacoes { get; } = [];

    /// <summary>Só vale com as alocações carregadas.</summary>
    public long Recebido => Alocacoes.Sum(a => a.ValorCentavos);

    public static Cobranca DaSessao(Sessao sessao, Paciente paciente, int? diaDoConvenio) => new()
    {
        PacienteId = sessao.PacienteId,
        Modalidade = sessao.Modalidade,
        ValorCentavos = sessao.LiquidoCentavos,
        Competencia = RegrasDeCobranca.Competencia(sessao.Data),
        Vencimento = VencimentoPadrao(sessao, paciente, diaDoConvenio),
    };

    /// <summary>O convênio paga no dia dele; os outros, conforme o combinado no cadastro.</summary>
    public static DateOnly VencimentoPadrao(Sessao sessao, Paciente paciente, int? diaDoConvenio) => sessao.Modalidade.EhConvenio()
        ? RegrasDeCobranca.Vencimento(sessao.Data, null, diaDoConvenio)
        : RegrasDeCobranca.Vencimento(sessao.Data, paciente.Periodicidade, paciente.DiaVencimento);
}

/// <summary>Avaliação neuropsicológica contratada: entrada e parcelas são cobranças.</summary>
public sealed class Avaliacao
{
    public int Id { get; set; }
    public int PacienteId { get; set; }
    public Paciente? Paciente { get; set; }
    public long ValorCentavos { get; set; }
    public List<Cobranca> Parcelas { get; } = [];
}

/// <summary>Dinheiro que entrou, de um paciente ou de um convênio. O que não foi alocado é crédito de quem pagou.</summary>
public sealed class Recebimento
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public long ValorCentavos { get; set; }
    public FormaDePagamento? Forma { get; set; }

    public int? PacienteId { get; set; }
    public Paciente? Paciente { get; set; }
    public Modalidade? Convenio { get; set; }

    public List<Alocacao> Alocacoes { get; } = [];
}

/// <summary>Parte de um recebimento aplicada em uma cobrança.</summary>
public sealed class Alocacao
{
    public int Id { get; set; }
    public int RecebimentoId { get; set; }
    public Recebimento? Recebimento { get; set; }
    public int CobrancaId { get; set; }
    public Cobranca? Cobranca { get; set; }
    public long ValorCentavos { get; set; }
}

/// <summary>Dia em que o convênio costuma pagar. Sem registro, vale o último dia do mês seguinte.</summary>
public sealed class VencimentoDeConvenio
{
    public Modalidade Convenio { get; set; }
    public int? Dia { get; set; }
}
