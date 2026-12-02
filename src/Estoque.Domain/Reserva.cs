using Estoque.Domain.Comum;

namespace Estoque.Domain;

public enum StatusReserva
{
    Ativa = 1,
    Baixada = 2,
    Cancelada = 3,
    Expirada = 4
}

/// <summary>
/// Separa saldo para um pedido. Enquanto ativa, a quantidade fica indisponível para outras saídas.
/// Termina em baixa (vira saída física), cancelamento ou expiração.
/// </summary>
public sealed class Reserva
{
    private Reserva() { }

    public Guid Id { get; private set; }
    public Guid ProdutoId { get; private set; }
    public Guid DepositoId { get; private set; }
    public decimal Quantidade { get; private set; }
    public string PedidoRef { get; private set; } = default!;
    public StatusReserva Status { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset ExpiraEm { get; private set; }
    public DateTimeOffset? EncerradaEm { get; private set; }
    public string Usuario { get; private set; } = default!;

    public static Reserva Criar(Guid produtoId, Guid depositoId, decimal quantidade, string pedidoRef, TimeSpan validade,
        string usuario, DateTimeOffset agora)
    {
        Garantir.QuantidadePositiva(quantidade);
        if (validade <= TimeSpan.Zero || validade > TimeSpan.FromDays(30))
            throw new RegraDeNegocioException("validade_invalida", "A validade da reserva deve estar entre 1 minuto e 30 dias.");
        return new Reserva
        {
            Id = Guid.CreateVersion7(),
            ProdutoId = produtoId,
            DepositoId = depositoId,
            Quantidade = quantidade,
            PedidoRef = Garantir.Texto(pedidoRef, "pedidoRef", 60),
            Status = StatusReserva.Ativa,
            CriadaEm = agora,
            ExpiraEm = agora.Add(validade),
            Usuario = Garantir.Texto(usuario, "usuario", 120)
        };
    }

    public bool Vencida(DateTimeOffset agora) => Status == StatusReserva.Ativa && agora >= ExpiraEm;

    public void Baixar(DateTimeOffset agora)
    {
        GarantirAtiva();
        if (Vencida(agora))
            throw new RegraDeNegocioException("reserva_vencida", "A reserva venceu e não pode ser baixada.");
        Encerrar(StatusReserva.Baixada, agora);
    }

    public void Cancelar(DateTimeOffset agora)
    {
        GarantirAtiva();
        Encerrar(StatusReserva.Cancelada, agora);
    }

    public void Expirar(DateTimeOffset agora)
    {
        GarantirAtiva();
        if (!Vencida(agora))
            throw new RegraDeNegocioException("reserva_nao_vencida", "A reserva ainda está dentro da validade.");
        Encerrar(StatusReserva.Expirada, agora);
    }

    private void GarantirAtiva()
    {
        if (Status != StatusReserva.Ativa)
            throw new RegraDeNegocioException("reserva_encerrada", $"A reserva já está {Status.ToString().ToLowerInvariant()}.");
    }

    private void Encerrar(StatusReserva status, DateTimeOffset agora)
    {
        Status = status;
        EncerradaEm = agora;
    }
}
