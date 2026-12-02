using Estoque.Domain.Comum;

namespace Estoque.Domain;

public enum TipoMovimentacao
{
    Entrada = 1,
    Saida = 2,
    Transferencia = 3,
    Ajuste = 4,
    BaixaReserva = 5,
    Estorno = 6
}

/// <summary>
/// Registro imutável de uma mudança de saldo físico. Convenção única para todos os tipos:
/// a quantidade (sempre positiva) sai do depósito de origem e entra no de destino.
/// Por isso o saldo físico de um depósito = soma(destino) − soma(origem), recalculável a partir do extrato.
/// Correções são feitas com um <see cref="TipoMovimentacao.Estorno"/>, nunca com update/delete.
/// </summary>
public sealed class Movimentacao
{
    private Movimentacao() { }

    public Guid Id { get; private set; }
    public TipoMovimentacao Tipo { get; private set; }
    public Guid ProdutoId { get; private set; }
    public Guid? DepositoOrigemId { get; private set; }
    public Guid? DepositoDestinoId { get; private set; }
    public decimal Quantidade { get; private set; }
    public string? Motivo { get; private set; }
    public string Usuario { get; private set; } = default!;
    public DateTimeOffset CriadoEm { get; private set; }
    public Guid? FornecedorId { get; private set; }
    public Guid? ReservaId { get; private set; }
    public Guid? MovimentacaoEstornadaId { get; private set; }
    public string? ChaveIdempotencia { get; private set; }
    public string? HashRequisicao { get; private set; }

    public static Movimentacao Entrada(Guid produtoId, Guid depositoId, decimal quantidade, Guid? fornecedorId, string usuario, DateTimeOffset agora)
    {
        var entrada = Nova(TipoMovimentacao.Entrada, produtoId, null, depositoId, quantidade, null, usuario, agora);
        entrada.FornecedorId = fornecedorId;
        return entrada;
    }

    public static Movimentacao Saida(Guid produtoId, Guid depositoId, decimal quantidade, string? motivo, string usuario, DateTimeOffset agora) =>
        Nova(TipoMovimentacao.Saida, produtoId, depositoId, null, quantidade, motivo, usuario, agora);

    public static Movimentacao Transferencia(Guid produtoId, Guid origemId, Guid destinoId, decimal quantidade, string usuario, DateTimeOffset agora)
    {
        if (origemId == destinoId)
            throw new RegraDeNegocioException("transferencia_mesmo_deposito", "Origem e destino da transferência devem ser diferentes.");
        return Nova(TipoMovimentacao.Transferencia, produtoId, origemId, destinoId, quantidade, null, usuario, agora);
    }

    /// <param name="diferenca">Positiva = sobra (entra no depósito); negativa = falta (sai do depósito).</param>
    public static Movimentacao Ajuste(Guid produtoId, Guid depositoId, decimal diferenca, string motivo, string usuario, DateTimeOffset agora)
    {
        var motivoValidado = Garantir.Texto(motivo, "motivo", 500);
        return diferenca > 0
            ? Nova(TipoMovimentacao.Ajuste, produtoId, null, depositoId, diferenca, motivoValidado, usuario, agora)
            : Nova(TipoMovimentacao.Ajuste, produtoId, depositoId, null, -diferenca, motivoValidado, usuario, agora);
    }

    public static Movimentacao BaixaDeReserva(Reserva reserva, string usuario, DateTimeOffset agora)
    {
        var baixa = Nova(TipoMovimentacao.BaixaReserva, reserva.ProdutoId, reserva.DepositoId, null, reserva.Quantidade,
            $"Pedido {reserva.PedidoRef}", usuario, agora);
        baixa.ReservaId = reserva.Id;
        return baixa;
    }

    /// <summary>Cria o estorno: mesma quantidade, origem e destino invertidos.</summary>
    public Movimentacao Estornar(string motivo, string usuario, DateTimeOffset agora)
    {
        if (Tipo == TipoMovimentacao.Estorno)
            throw new RegraDeNegocioException("estorno_de_estorno", "Um estorno não pode ser estornado; registre uma nova movimentação.");
        var estorno = Nova(TipoMovimentacao.Estorno, ProdutoId, DepositoDestinoId, DepositoOrigemId, Quantidade,
            Garantir.Texto(motivo, "motivo", 500), usuario, agora);
        estorno.MovimentacaoEstornadaId = Id;
        return estorno;
    }

    /// <summary>Aplica o efeito no saldo físico. Saldos devem corresponder à origem/destino.</summary>
    public void AplicarEm(Saldo? origem, Saldo? destino)
    {
        if ((DepositoOrigemId is null) != (origem is null) || (DepositoDestinoId is null) != (destino is null))
            throw new InvalidOperationException("Saldos informados não correspondem à movimentação.");
        origem?.Sair(Quantidade);
        destino?.Entrar(Quantidade);
    }

    public void DefinirIdempotencia(string chave, string hashRequisicao)
    {
        ChaveIdempotencia = chave;
        HashRequisicao = hashRequisicao;
    }

    private static Movimentacao Nova(TipoMovimentacao tipo, Guid produtoId, Guid? origem, Guid? destino, decimal quantidade,
        string? motivo, string usuario, DateTimeOffset agora)
    {
        Garantir.QuantidadePositiva(quantidade);
        return new Movimentacao
        {
            Id = Guid.CreateVersion7(),
            Tipo = tipo,
            ProdutoId = produtoId,
            DepositoOrigemId = origem,
            DepositoDestinoId = destino,
            Quantidade = quantidade,
            Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
            Usuario = Garantir.Texto(usuario, "usuario", 120),
            CriadoEm = agora
        };
    }
}
