using System.Net;
using System.Net.Http.Json;
using Estoque.Application;
using Estoque.Application.Movimentacoes;
using Estoque.Application.Saldos;
using Estoque.IntegrationTests.Infra;

namespace Estoque.IntegrationTests;

[Collection(ColecaoApi.Nome)]
public class MovimentacaoTests(ApiFactory api)
{
    private readonly Cenario _c = new(api);

    [Fact]
    public async Task Fluxo_completo_mantem_saldo_igual_ao_recalculado_pelo_extrato()
    {
        var produto = await _c.NovoProdutoAsync();
        var cd = await _c.NovoDepositoAsync();
        var loja = await _c.NovoDepositoAsync();

        await _c.EntradaAsync(produto.Id, cd.Id, 100);
        (await _c.Operador.PostAsJsonAsync("/api/movimentacoes/saida", new SaidaRequest(produto.Id, cd.Id, 30, "Venda balcão"))).EnsureSuccessStatusCode();
        var transferencia = await (await _c.Operador.PostAsJsonAsync("/api/movimentacoes/transferencia",
            new TransferenciaRequest(produto.Id, cd.Id, loja.Id, 25))).LerAsync<MovimentacaoDto>();
        (await _c.Admin.PostAsJsonAsync("/api/movimentacoes/ajuste", new AjusteRequest(produto.Id, cd.Id, 40, "Inventário mensal"))).EnsureSuccessStatusCode();
        (await _c.Operador.PostAsJsonAsync($"/api/movimentacoes/{transferencia.Id}/estorno", new EstornoRequest("Transferência indevida"))).EnsureSuccessStatusCode();

        Assert.Equal(65, (await _c.SaldoAsync(produto.Id, cd.Id))!.QuantidadeFisica);
        Assert.Equal(0, (await _c.SaldoAsync(produto.Id, loja.Id))!.QuantidadeFisica);

        var conciliacao = await (await _c.Leitor.GetAsync($"/api/saldos/conciliacao/{produto.Id}")).LerAsync<List<ConciliacaoDto>>();
        Assert.Equal(2, conciliacao.Count);
        Assert.All(conciliacao, c => Assert.True(c.Consistente, $"Divergência no depósito {c.DepositoId}"));

        var extrato = await (await _c.Leitor.GetAsync($"/api/movimentacoes?produtoId={produto.Id}")).LerAsync<Pagina<MovimentacaoDto>>();
        Assert.Equal(5, extrato.Total);
        Assert.Equal("Estorno", extrato.Itens[0].Tipo); // mais recente primeiro
    }

    [Fact]
    public async Task Saida_acima_do_disponivel_retorna_422_com_codigo()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 5);

        var resposta = await _c.Operador.PostAsJsonAsync("/api/movimentacoes/saida", new SaidaRequest(produto.Id, deposito.Id, 6, null));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        Assert.Equal("saldo_insuficiente", await resposta.CodigoDoProblemaAsync());
        Assert.Equal(5, (await _c.SaldoAsync(produto.Id, deposito.Id))!.QuantidadeFisica);
    }

    [Fact]
    public async Task Transferencia_sem_saldo_nao_altera_nenhum_deposito()
    {
        var produto = await _c.NovoProdutoAsync();
        var origem = await _c.NovoDepositoAsync();
        var destino = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, origem.Id, 3);

        var resposta = await _c.Operador.PostAsJsonAsync("/api/movimentacoes/transferencia", new TransferenciaRequest(produto.Id, origem.Id, destino.Id, 4));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        Assert.Equal(3, (await _c.SaldoAsync(produto.Id, origem.Id))!.QuantidadeFisica);
        Assert.Null(await _c.SaldoAsync(produto.Id, destino.Id));
    }

    [Fact]
    public async Task Cinquenta_saidas_simultaneas_sobre_saldo_10_resultam_em_exatamente_10_sucessos()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
            _c.Operador.PostAsJsonAsync("/api/movimentacoes/saida", new SaidaRequest(produto.Id, deposito.Id, 1, "Teste de concorrência"))));

        Assert.Equal(10, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(respostas.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.UnprocessableEntity, HttpStatusCode.Conflict }));

        var saldo = await _c.SaldoAsync(produto.Id, deposito.Id);
        Assert.Equal(0, saldo!.QuantidadeFisica);
        var saidas = await (await _c.Leitor.GetAsync($"/api/movimentacoes?produtoId={produto.Id}&tipo=Saida")).LerAsync<Pagina<MovimentacaoDto>>();
        Assert.Equal(10, saidas.Total);
    }

    [Fact]
    public async Task Estorno_so_pode_acontecer_uma_vez_mesmo_em_paralelo()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        var entrada = await _c.EntradaAsync(produto.Id, deposito.Id, 10);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            _c.Operador.PostAsJsonAsync($"/api/movimentacoes/{entrada.Id}/estorno", new EstornoRequest("Lançamento duplicado"))));

        Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(0, (await _c.SaldoAsync(produto.Id, deposito.Id))!.QuantidadeFisica);
    }

    [Fact]
    public async Task Requisicao_invalida_retorna_400_com_erros_por_campo()
    {
        var resposta = await _c.Operador.PostAsJsonAsync("/api/movimentacoes/entrada", new EntradaRequest(Guid.Empty, Guid.NewGuid(), 0, null));

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync();
        Assert.Contains("ProdutoId", corpo);
        Assert.Contains("Quantidade", corpo);
    }

    [Fact]
    public async Task Produto_abaixo_do_minimo_aparece_no_alerta()
    {
        var produto = await _c.NovoProdutoAsync(estoqueMinimo: 20);
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 5);

        var alertas = await (await _c.Leitor.GetAsync("/api/saldos/abaixo-do-minimo")).LerAsync<List<AlertaEstoqueDto>>();

        var alerta = Assert.Single(alertas, a => a.ProdutoId == produto.Id);
        Assert.Equal(5, alerta.QuantidadeDisponivel);
    }
}
