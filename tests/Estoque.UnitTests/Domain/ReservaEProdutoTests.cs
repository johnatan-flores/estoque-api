using Estoque.Domain;
using Estoque.Domain.Comum;

namespace Estoque.UnitTests.Domain;

public class ReservaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static Reserva NovaReserva() =>
        Reserva.Criar(Guid.NewGuid(), Guid.NewGuid(), 2, "PED-1001", TimeSpan.FromHours(1), "ana", Agora);

    [Fact]
    public void Reserva_vencida_nao_pode_ser_baixada()
    {
        var reserva = NovaReserva();
        var ex = Assert.Throws<RegraDeNegocioException>(() => reserva.Baixar(Agora.AddHours(2)));
        Assert.Equal("reserva_vencida", ex.Codigo);
    }

    [Fact]
    public void Reserva_encerrada_nao_muda_de_estado()
    {
        var reserva = NovaReserva();
        reserva.Cancelar(Agora);
        Assert.Throws<RegraDeNegocioException>(() => reserva.Baixar(Agora));
        Assert.Throws<RegraDeNegocioException>(() => reserva.Cancelar(Agora));
        Assert.Equal(StatusReserva.Cancelada, reserva.Status);
    }

    [Fact]
    public void Expirar_so_vale_apos_a_validade()
    {
        var reserva = NovaReserva();
        Assert.Throws<RegraDeNegocioException>(() => reserva.Expirar(Agora.AddMinutes(30)));
        reserva.Expirar(Agora.AddHours(1));
        Assert.Equal(StatusReserva.Expirada, reserva.Status);
    }

    [Fact]
    public void Validade_fora_do_intervalo_e_recusada()
    {
        Assert.Throws<RegraDeNegocioException>(() =>
            Reserva.Criar(Guid.NewGuid(), Guid.NewGuid(), 1, "PED-1", TimeSpan.FromDays(31), "ana", Agora));
    }
}

public class ProdutoTests
{
    [Fact]
    public void Sku_e_unidade_sao_normalizados()
    {
        var produto = Produto.Criar("  cab-usb-c ", "Cabo USB-C", "un", 5, null, DateTimeOffset.UtcNow);
        Assert.Equal("CAB-USB-C", produto.Sku);
        Assert.Equal("UN", produto.Unidade);
    }

    [Fact]
    public void Estoque_minimo_negativo_e_recusado()
    {
        Assert.Throws<RegraDeNegocioException>(() => Produto.Criar("SKU", "Item", "UN", -1, null, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Produto_inativo_nao_aceita_movimentacao()
    {
        var produto = Produto.Criar("SKU", "Item", "UN", 0, null, DateTimeOffset.UtcNow);
        produto.Inativar();
        var ex = Assert.Throws<RegraDeNegocioException>(produto.GarantirAtivo);
        Assert.Equal("produto_inativo", ex.Codigo);
    }

    [Fact]
    public void Fornecedor_com_cnpj_invalido_e_recusado()
    {
        Assert.Throws<RegraDeNegocioException>(() => Fornecedor.Criar("Fornecedor Exemplo", "123"));
        Assert.Equal("00000000000191", Fornecedor.Criar("Fornecedor Exemplo", "00.000.000/0001-91").Documento);
    }
}
