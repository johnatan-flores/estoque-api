using System.Net.Http.Json;
using Estoque.Api.Infra;
using Estoque.Application.Cadastros;
using Estoque.Application.Movimentacoes;
using Estoque.Application.Saldos;

namespace Estoque.IntegrationTests.Infra;

/// <summary>Monta dados isolados por teste (SKU e depósitos únicos), sem depender de ordem de execução.</summary>
public sealed class Cenario(ApiFactory api)
{
    public HttpClient Admin { get; } = api.ClienteComo(Perfis.Admin, "admin");
    public HttpClient Operador { get; } = api.ClienteComo(Perfis.Operador, "operador");
    public HttpClient Leitor { get; } = api.ClienteComo(Perfis.Leitor, "leitor");

    public async Task<DepositoDto> NovoDepositoAsync() =>
        await (await Admin.PostAsJsonAsync("/api/depositos", new CriarDepositoRequest($"Dep {Guid.NewGuid():N}"[..20]))).LerAsync<DepositoDto>();

    public async Task<ProdutoDto> NovoProdutoAsync(decimal estoqueMinimo = 0) =>
        await (await Admin.PostAsJsonAsync("/api/produtos",
            new CriarProdutoRequest($"SKU-{Guid.NewGuid():N}"[..20], "Produto de teste", "UN", estoqueMinimo, null))).LerAsync<ProdutoDto>();

    public async Task<MovimentacaoDto> EntradaAsync(Guid produto, Guid deposito, decimal quantidade) =>
        await (await Operador.PostAsJsonAsync("/api/movimentacoes/entrada", new EntradaRequest(produto, deposito, quantidade, null))).LerAsync<MovimentacaoDto>();

    public async Task<SaldoDto?> SaldoAsync(Guid produto, Guid deposito) =>
        (await (await Leitor.GetAsync($"/api/saldos?produtoId={produto}&depositoId={deposito}")).LerAsync<List<SaldoDto>>()).SingleOrDefault();
}
