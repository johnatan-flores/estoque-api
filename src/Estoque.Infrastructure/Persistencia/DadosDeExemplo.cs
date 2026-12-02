using Estoque.Domain;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Infrastructure.Persistencia;

/// <summary>
/// Popula o banco de desenvolvimento com dados 100% fictícios. Nunca use dump de produção.
/// As entradas passam pelas mesmas regras de domínio da API, então o saldo nasce consistente com o extrato.
/// </summary>
public sealed class DadosDeExemplo(AppDbContext db, TimeProvider relogio)
{
    public async Task AplicarAsync(CancellationToken ct = default)
    {
        if (await db.Produtos.AnyAsync(ct)) return;

        var agora = relogio.GetUtcNow();
        var central = Deposito.Criar("CD Central");
        var loja = Deposito.Criar("Loja Centro");
        var perifericos = Categoria.Criar("Periféricos");
        var cabos = Categoria.Criar("Cabos");
        var fornecedor = Fornecedor.Criar("Distribuidora Exemplo Ltda", "00000000000191");

        var produtos = new[]
        {
            Produto.Criar("MOU-001", "Mouse óptico USB", "UN", 20, perifericos.Id, agora),
            Produto.Criar("TEC-001", "Teclado ABNT2", "UN", 10, perifericos.Id, agora),
            Produto.Criar("CAB-HDMI-2M", "Cabo HDMI 2 m", "UN", 30, cabos.Id, agora),
            Produto.Criar("CAB-REDE-BOB", "Cabo de rede CAT6 (bobina)", "M", 100, cabos.Id, agora)
        };
        var entradas = new (int Produto, Deposito Deposito, decimal Quantidade)[]
        {
            (0, central, 150), (0, loja, 12), (1, central, 8), (2, central, 60), (3, central, 305.5m)
        };

        db.AddRange(central, loja, perifericos, cabos, fornecedor);
        db.AddRange(produtos);
        foreach (var (indice, deposito, quantidade) in entradas)
        {
            var saldo = Saldo.Novo(produtos[indice].Id, deposito.Id);
            var mov = Movimentacao.Entrada(produtos[indice].Id, deposito.Id, quantidade, fornecedor.Id, "seed", agora);
            mov.AplicarEm(null, saldo);
            db.AddRange(saldo, mov);
        }
        await db.SaveChangesAsync(ct);
    }
}
