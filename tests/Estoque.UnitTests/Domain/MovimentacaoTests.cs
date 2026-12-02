using Estoque.Domain;
using Estoque.Domain.Comum;

namespace Estoque.UnitTests.Domain;

public class MovimentacaoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-3));
    private readonly Guid _produto = Guid.NewGuid();
    private readonly Guid _depA = Guid.NewGuid();
    private readonly Guid _depB = Guid.NewGuid();

    [Fact]
    public void Transferencia_para_o_mesmo_deposito_e_recusada()
    {
        var ex = Assert.Throws<RegraDeNegocioException>(() =>
            Movimentacao.Transferencia(_produto, _depA, _depA, 1, "ana", Agora));
        Assert.Equal("transferencia_mesmo_deposito", ex.Codigo);
    }

    [Fact]
    public void Transferencia_sem_saldo_na_origem_nao_altera_o_destino()
    {
        var origem = Saldo.Novo(_produto, _depA);
        origem.Entrar(2);
        var destino = Saldo.Novo(_produto, _depB);
        var transferencia = Movimentacao.Transferencia(_produto, _depA, _depB, 5, "ana", Agora);

        Assert.Throws<RegraDeNegocioException>(() => transferencia.AplicarEm(origem, destino));
        Assert.Equal(2, origem.QuantidadeFisica);
        Assert.Equal(0, destino.QuantidadeFisica);
    }

    [Fact]
    public void Estorno_inverte_origem_e_destino_e_referencia_a_original()
    {
        var transferencia = Movimentacao.Transferencia(_produto, _depA, _depB, 3, "ana", Agora);
        var estorno = transferencia.Estornar("Lançado no depósito errado", "bruno", Agora.AddMinutes(5));

        Assert.Equal(TipoMovimentacao.Estorno, estorno.Tipo);
        Assert.Equal(_depB, estorno.DepositoOrigemId);
        Assert.Equal(_depA, estorno.DepositoDestinoId);
        Assert.Equal(3, estorno.Quantidade);
        Assert.Equal(transferencia.Id, estorno.MovimentacaoEstornadaId);
    }

    [Fact]
    public void Estorno_de_estorno_e_recusado()
    {
        var entrada = Movimentacao.Entrada(_produto, _depA, 3, null, "ana", Agora);
        var estorno = entrada.Estornar("Duplicada", "ana", Agora);
        var ex = Assert.Throws<RegraDeNegocioException>(() => estorno.Estornar("Desfazer", "ana", Agora));
        Assert.Equal("estorno_de_estorno", ex.Codigo);
    }

    [Fact]
    public void Estorno_exige_motivo()
    {
        var entrada = Movimentacao.Entrada(_produto, _depA, 3, null, "ana", Agora);
        Assert.Throws<RegraDeNegocioException>(() => entrada.Estornar("  ", "ana", Agora));
    }

    [Fact]
    public void Ajuste_negativo_sai_do_deposito_e_positivo_entra()
    {
        var falta = Movimentacao.Ajuste(_produto, _depA, -4, "Quebra", "ana", Agora);
        Assert.Equal(_depA, falta.DepositoOrigemId);
        Assert.Null(falta.DepositoDestinoId);
        Assert.Equal(4, falta.Quantidade);

        var sobra = Movimentacao.Ajuste(_produto, _depA, 2, "Contagem", "ana", Agora);
        Assert.Equal(_depA, sobra.DepositoDestinoId);
        Assert.Null(sobra.DepositoOrigemId);
    }

    [Fact]
    public void Ajuste_exige_motivo()
    {
        Assert.Throws<RegraDeNegocioException>(() => Movimentacao.Ajuste(_produto, _depA, 1, "", "ana", Agora));
    }

    [Fact]
    public void Saldo_fisico_e_recalculavel_a_partir_do_extrato()
    {
        var saldos = new Dictionary<Guid, Saldo> { [_depA] = Saldo.Novo(_produto, _depA), [_depB] = Saldo.Novo(_produto, _depB) };
        var extrato = new List<Movimentacao>();

        void Registrar(Movimentacao m)
        {
            m.AplicarEm(m.DepositoOrigemId is { } o ? saldos[o] : null, m.DepositoDestinoId is { } d ? saldos[d] : null);
            extrato.Add(m);
        }

        Registrar(Movimentacao.Entrada(_produto, _depA, 100, null, "ana", Agora));
        Registrar(Movimentacao.Saida(_produto, _depA, 30, null, "ana", Agora));
        var transferencia = Movimentacao.Transferencia(_produto, _depA, _depB, 25, "ana", Agora);
        Registrar(transferencia);
        Registrar(Movimentacao.Ajuste(_produto, _depA, -5, "Avaria", "ana", Agora));
        Registrar(transferencia.Estornar("Engano", "ana", Agora));

        foreach (var (deposito, saldo) in saldos)
        {
            var recalculado = extrato.Where(m => m.DepositoDestinoId == deposito).Sum(m => m.Quantidade)
                            - extrato.Where(m => m.DepositoOrigemId == deposito).Sum(m => m.Quantidade);
            Assert.Equal(saldo.QuantidadeFisica, recalculado);
        }
        Assert.Equal(65, saldos[_depA].QuantidadeFisica);
        Assert.Equal(0, saldos[_depB].QuantidadeFisica);
    }
}
