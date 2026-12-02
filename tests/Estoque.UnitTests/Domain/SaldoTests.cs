using Estoque.Domain;
using Estoque.Domain.Comum;

namespace Estoque.UnitTests.Domain;

public class SaldoTests
{
    private static Saldo SaldoCom(decimal fisico, decimal reservado = 0)
    {
        var saldo = Saldo.Novo(Guid.NewGuid(), Guid.NewGuid());
        if (fisico > 0) saldo.Entrar(fisico);
        if (reservado > 0) saldo.Reservar(reservado);
        return saldo;
    }

    [Fact]
    public void Entrada_soma_ao_fisico()
    {
        var saldo = SaldoCom(10);
        saldo.Entrar(2.5m);
        Assert.Equal(12.5m, saldo.QuantidadeFisica);
    }

    [Fact]
    public void Mensagem_de_saldo_insuficiente_formata_quantidade_sem_zeros_e_com_virgula()
    {
        var saldo = SaldoCom(8.000m);
        var ex = Assert.Throws<RegraDeNegocioException>(() => saldo.Sair(12.5m));
        Assert.Contains("disponível 8, solicitado 12,5", ex.Message);
    }

    [Fact]
    public void Saida_maior_que_o_disponivel_e_recusada_e_nao_altera_o_saldo()
    {
        var saldo = SaldoCom(5);
        var ex = Assert.Throws<RegraDeNegocioException>(() => saldo.Sair(6));
        Assert.Equal("saldo_insuficiente", ex.Codigo);
        Assert.Equal(5, saldo.QuantidadeFisica);
    }

    [Fact]
    public void Saida_nao_pode_consumir_quantidade_reservada()
    {
        var saldo = SaldoCom(fisico: 10, reservado: 8);
        Assert.Equal(2, saldo.QuantidadeDisponivel);
        Assert.Throws<RegraDeNegocioException>(() => saldo.Sair(3));
        saldo.Sair(2);
        Assert.Equal(8, saldo.QuantidadeFisica);
    }

    [Fact]
    public void Reserva_acima_do_disponivel_e_recusada()
    {
        var saldo = SaldoCom(fisico: 10, reservado: 7);
        Assert.Throws<RegraDeNegocioException>(() => saldo.Reservar(4));
    }

    [Fact]
    public void Baixar_reservado_reduz_fisico_e_reservado()
    {
        var saldo = SaldoCom(fisico: 10, reservado: 4);
        saldo.BaixarReservado(4);
        Assert.Equal(6, saldo.QuantidadeFisica);
        Assert.Equal(0, saldo.QuantidadeReservada);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantidade_zero_ou_negativa_e_recusada(decimal quantidade)
    {
        var saldo = SaldoCom(10);
        Assert.Throws<RegraDeNegocioException>(() => saldo.Entrar(quantidade));
        Assert.Throws<RegraDeNegocioException>(() => saldo.Sair(quantidade));
        Assert.Throws<RegraDeNegocioException>(() => saldo.Reservar(quantidade));
    }

    [Fact]
    public void Ajuste_retorna_a_diferenca_e_define_o_fisico()
    {
        var saldo = SaldoCom(10);
        Assert.Equal(-3, saldo.AjustarPara(7));
        Assert.Equal(7, saldo.QuantidadeFisica);
        Assert.Equal(5, saldo.AjustarPara(12));
    }

    [Fact]
    public void Ajuste_abaixo_do_reservado_e_recusado()
    {
        var saldo = SaldoCom(fisico: 10, reservado: 6);
        var ex = Assert.Throws<RegraDeNegocioException>(() => saldo.AjustarPara(5));
        Assert.Equal("ajuste_abaixo_do_reservado", ex.Codigo);
    }

    [Fact]
    public void Ajuste_sem_diferenca_e_recusado()
    {
        var saldo = SaldoCom(10);
        Assert.Throws<RegraDeNegocioException>(() => saldo.AjustarPara(10));
    }
}
