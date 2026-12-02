using Estoque.Domain;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application.Saldos;

public sealed record SaldoDto(
    Guid ProdutoId, string Sku, string Produto, Guid DepositoId, string Deposito,
    decimal QuantidadeFisica, decimal QuantidadeReservada, decimal QuantidadeDisponivel);

public sealed record AlertaEstoqueDto(Guid ProdutoId, string Sku, string Produto, decimal EstoqueMinimo, decimal QuantidadeDisponivel);

/// <summary>Comparação entre o saldo gravado e o recalculado a partir do extrato. Divergência indica bug.</summary>
public sealed record ConciliacaoDto(Guid ProdutoId, Guid DepositoId, decimal SaldoGravado, decimal SaldoRecalculado, bool Consistente);

public sealed class SaldoService(IAppDbContext db)
{
    public async Task<IReadOnlyList<SaldoDto>> ConsultarAsync(Guid? produtoId, Guid? depositoId, CancellationToken ct)
    {
        var consulta =
            from s in db.Saldos.AsNoTracking()
            join p in db.Produtos on s.ProdutoId equals p.Id
            join d in db.Depositos on s.DepositoId equals d.Id
            where (produtoId == null || s.ProdutoId == produtoId) && (depositoId == null || s.DepositoId == depositoId)
            orderby p.Sku, d.Nome
            select new SaldoDto(p.Id, p.Sku, p.Nome, d.Id, d.Nome,
                s.QuantidadeFisica, s.QuantidadeReservada, s.QuantidadeFisica - s.QuantidadeReservada);
        return await consulta.Take(1000).ToListAsync(ct);
    }

    /// <summary>Produtos ativos cuja soma do disponível em todos os depósitos está abaixo do mínimo.</summary>
    public async Task<IReadOnlyList<AlertaEstoqueDto>> AbaixoDoMinimoAsync(CancellationToken ct)
    {
        var consulta =
            from p in db.Produtos.AsNoTracking()
            where p.Ativo && p.EstoqueMinimo > 0
            let disponivel = db.Saldos.Where(s => s.ProdutoId == p.Id).Sum(s => (decimal?)(s.QuantidadeFisica - s.QuantidadeReservada)) ?? 0
            where disponivel < p.EstoqueMinimo
            orderby p.Sku
            select new AlertaEstoqueDto(p.Id, p.Sku, p.Nome, p.EstoqueMinimo, disponivel);
        return await consulta.ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ConciliacaoDto>> ConciliarAsync(Guid produtoId, CancellationToken ct)
    {
        var saldos = await db.Saldos.AsNoTracking().Where(s => s.ProdutoId == produtoId).ToListAsync(ct);
        var entradas = await db.Movimentacoes.AsNoTracking()
            .Where(m => m.ProdutoId == produtoId && m.DepositoDestinoId != null)
            .GroupBy(m => m.DepositoDestinoId!.Value).Select(g => new { Deposito = g.Key, Total = g.Sum(m => m.Quantidade) })
            .ToDictionaryAsync(x => x.Deposito, x => x.Total, ct);
        var saidas = await db.Movimentacoes.AsNoTracking()
            .Where(m => m.ProdutoId == produtoId && m.DepositoOrigemId != null)
            .GroupBy(m => m.DepositoOrigemId!.Value).Select(g => new { Deposito = g.Key, Total = g.Sum(m => m.Quantidade) })
            .ToDictionaryAsync(x => x.Deposito, x => x.Total, ct);

        return saldos.Select(s =>
        {
            var recalculado = entradas.GetValueOrDefault(s.DepositoId) - saidas.GetValueOrDefault(s.DepositoId);
            return new ConciliacaoDto(produtoId, s.DepositoId, s.QuantidadeFisica, recalculado, recalculado == s.QuantidadeFisica);
        }).ToList();
    }
}
