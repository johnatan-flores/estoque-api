using Estoque.Domain.Comum;

namespace Estoque.Domain;

/// <summary>
/// Saldo de um produto em um depósito. Nunca é editado diretamente pela API:
/// muda apenas como efeito de uma <see cref="Movimentacao"/> ou de uma <see cref="Reserva"/>.
/// <c>RowVersion</c> garante concorrência otimista (duas saídas simultâneas não vendem o mesmo saldo).
/// </summary>
public sealed class Saldo
{
    private Saldo() { }

    public Guid ProdutoId { get; private set; }
    public Guid DepositoId { get; private set; }
    public decimal QuantidadeFisica { get; private set; }
    public decimal QuantidadeReservada { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public decimal QuantidadeDisponivel => QuantidadeFisica - QuantidadeReservada;

    public static Saldo Novo(Guid produtoId, Guid depositoId) => new() { ProdutoId = produtoId, DepositoId = depositoId };

    public void Entrar(decimal quantidade)
    {
        Garantir.QuantidadePositiva(quantidade);
        QuantidadeFisica += quantidade;
    }

    public void Sair(decimal quantidade)
    {
        Garantir.QuantidadePositiva(quantidade);
        if (quantidade > QuantidadeDisponivel)
            throw SaldoInsuficiente(quantidade);
        QuantidadeFisica -= quantidade;
    }

    public void Reservar(decimal quantidade)
    {
        Garantir.QuantidadePositiva(quantidade);
        if (quantidade > QuantidadeDisponivel)
            throw SaldoInsuficiente(quantidade);
        QuantidadeReservada += quantidade;
    }

    public void LiberarReserva(decimal quantidade)
    {
        Garantir.QuantidadePositiva(quantidade);
        if (quantidade > QuantidadeReservada)
            throw new InvalidOperationException("Liberação maior que a quantidade reservada: estado inconsistente.");
        QuantidadeReservada -= quantidade;
    }

    /// <summary>Converte reserva em saída física (pedido faturado).</summary>
    public void BaixarReservado(decimal quantidade)
    {
        LiberarReserva(quantidade);
        QuantidadeFisica -= quantidade;
    }

    /// <summary>Ajuste de inventário: retorna a diferença (positiva = sobra, negativa = falta).</summary>
    public decimal AjustarPara(decimal quantidadeContada)
    {
        if (quantidadeContada < 0)
            throw new RegraDeNegocioException("quantidade_invalida", "A quantidade contada não pode ser negativa.");
        if (quantidadeContada < QuantidadeReservada)
            throw new RegraDeNegocioException("ajuste_abaixo_do_reservado",
                $"A contagem ({Garantir.Qtd(quantidadeContada)}) é menor que o reservado ({Garantir.Qtd(QuantidadeReservada)}). Cancele reservas antes de ajustar.");
        var diferenca = quantidadeContada - QuantidadeFisica;
        if (diferenca == 0)
            throw new RegraDeNegocioException("ajuste_sem_diferenca", "A contagem é igual ao saldo atual; não há o que ajustar.");
        QuantidadeFisica = quantidadeContada;
        return diferenca;
    }

    private RegraDeNegocioException SaldoInsuficiente(decimal solicitado) =>
        new("saldo_insuficiente", $"Saldo disponível insuficiente: disponível {Garantir.Qtd(QuantidadeDisponivel)}, solicitado {Garantir.Qtd(solicitado)}.");
}
