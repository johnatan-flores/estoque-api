using Estoque.Application.Movimentacoes;
using Estoque.Domain;
using Estoque.Domain.Comum;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application.Reservas;

public sealed record CriarReservaRequest(Guid ProdutoId, Guid DepositoId, decimal Quantidade, string PedidoRef, int? ValidadeMinutos);

public sealed record ReservaDto(
    Guid Id, Guid ProdutoId, Guid DepositoId, decimal Quantidade, string PedidoRef, string Status,
    DateTimeOffset CriadaEm, DateTimeOffset ExpiraEm, DateTimeOffset? EncerradaEm)
{
    public static ReservaDto De(Reserva r) =>
        new(r.Id, r.ProdutoId, r.DepositoId, r.Quantidade, r.PedidoRef, r.Status.ToString(), r.CriadaEm, r.ExpiraEm, r.EncerradaEm);
}

public sealed record BaixaReservaDto(ReservaDto Reserva, MovimentacaoDto Movimentacao);

public sealed class CriarReservaValidator : AbstractValidator<CriarReservaRequest>
{
    public CriarReservaValidator()
    {
        RuleFor(x => x.ProdutoId).NotEmpty();
        RuleFor(x => x.DepositoId).NotEmpty();
        RuleFor(x => x.Quantidade).GreaterThan(0).PrecisionScale(18, 3, ignoreTrailingZeros: true);
        RuleFor(x => x.PedidoRef).NotEmpty().MaximumLength(60);
        RuleFor(x => x.ValidadeMinutos).InclusiveBetween(1, 60 * 24 * 30);
    }
}

public sealed class ReservaService(IAppDbContext db, IUsuarioAtual usuario, TimeProvider relogio)
{
    private static readonly TimeSpan ValidadePadrao = TimeSpan.FromHours(24);

    public Task<ReservaDto> CriarAsync(CriarReservaRequest req, CancellationToken ct) =>
        Concorrencia.ExecutarAsync(db, async () =>
        {
            var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.ProdutoId, ct)
                ?? throw new NaoEncontradoException("Produto", req.ProdutoId);
            produto.GarantirAtivo();
            var saldo = await db.Saldos.FirstOrDefaultAsync(s => s.ProdutoId == req.ProdutoId && s.DepositoId == req.DepositoId, ct)
                ?? throw new RegraDeNegocioException("saldo_insuficiente", "Não há saldo deste produto no depósito informado.");

            var validade = req.ValidadeMinutos is { } minutos ? TimeSpan.FromMinutes(minutos) : ValidadePadrao;
            var reserva = Reserva.Criar(req.ProdutoId, req.DepositoId, req.Quantidade, req.PedidoRef, validade, usuario.Nome, relogio.GetUtcNow());
            saldo.Reservar(reserva.Quantidade);
            db.Reservas.Add(reserva);
            await db.SaveChangesAsync(ct);
            return ReservaDto.De(reserva);
        }, ct);

    /// <summary>Converte a reserva em saída física e registra a movimentação de baixa.</summary>
    public Task<BaixaReservaDto> BaixarAsync(Guid id, CancellationToken ct) =>
        Concorrencia.ExecutarAsync(db, async () =>
        {
            var (reserva, saldo) = await CarregarAsync(id, ct);
            var agora = relogio.GetUtcNow();
            reserva.Baixar(agora);
            saldo.BaixarReservado(reserva.Quantidade);
            var mov = Movimentacao.BaixaDeReserva(reserva, usuario.Nome, agora);
            db.Movimentacoes.Add(mov);
            await db.SaveChangesAsync(ct);
            return new BaixaReservaDto(ReservaDto.De(reserva), MovimentacaoDto.De(mov));
        }, ct);

    public Task<ReservaDto> CancelarAsync(Guid id, CancellationToken ct) =>
        Concorrencia.ExecutarAsync(db, async () =>
        {
            var (reserva, saldo) = await CarregarAsync(id, ct);
            reserva.Cancelar(relogio.GetUtcNow());
            saldo.LiberarReserva(reserva.Quantidade);
            await db.SaveChangesAsync(ct);
            return ReservaDto.De(reserva);
        }, ct);

    public async Task<ReservaDto> ObterAsync(Guid id, CancellationToken ct)
    {
        var reserva = await db.Reservas.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new NaoEncontradoException("Reserva", id);
        return ReservaDto.De(reserva);
    }

    /// <summary>Expira reservas vencidas e devolve o saldo. Chamado periodicamente por um worker.</summary>
    public async Task<int> ExpirarVencidasAsync(int lote, CancellationToken ct)
    {
        var agora = relogio.GetUtcNow();
        var ids = await db.Reservas.AsNoTracking()
            .Where(r => r.Status == StatusReserva.Ativa && r.ExpiraEm <= agora)
            .OrderBy(r => r.ExpiraEm).Select(r => r.Id).Take(lote).ToListAsync(ct);

        var expiradas = 0;
        foreach (var id in ids)
        {
            expiradas += await Concorrencia.ExecutarAsync(db, async () =>
            {
                var (reserva, saldo) = await CarregarAsync(id, ct);
                if (!reserva.Vencida(relogio.GetUtcNow())) return 0; // baixada/cancelada no meio do caminho
                reserva.Expirar(relogio.GetUtcNow());
                saldo.LiberarReserva(reserva.Quantidade);
                await db.SaveChangesAsync(ct);
                return 1;
            }, ct);
        }
        return expiradas;
    }

    private async Task<(Reserva, Saldo)> CarregarAsync(Guid id, CancellationToken ct)
    {
        var reserva = await db.Reservas.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NaoEncontradoException("Reserva", id);
        var saldo = await db.Saldos.FirstAsync(s => s.ProdutoId == reserva.ProdutoId && s.DepositoId == reserva.DepositoId, ct);
        return (reserva, saldo);
    }
}
