using System.Net;
using System.Net.Http.Json;
using Estoque.Application.Movimentacoes;
using Estoque.Application.Reservas;
using Estoque.IntegrationTests.Infra;
using Microsoft.Extensions.DependencyInjection;

namespace Estoque.IntegrationTests;

[Collection(ColecaoApi.Nome)]
public class IdempotenciaTests(ApiFactory api)
{
    private readonly Cenario _c = new(api);

    private HttpRequestMessage Saida(Guid produto, Guid deposito, decimal quantidade, string chave) =>
        new(HttpMethod.Post, "/api/movimentacoes/saida")
        {
            Content = JsonContent.Create(new SaidaRequest(produto, deposito, quantidade, null)),
            Headers = { { "Idempotency-Key", chave } }
        };

    [Fact]
    public async Task Mesma_chave_repete_a_resposta_sem_baixar_o_saldo_de_novo()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);
        var chave = Guid.NewGuid().ToString();

        var primeira = await _c.Operador.SendAsync(Saida(produto.Id, deposito.Id, 3, chave));
        var segunda = await _c.Operador.SendAsync(Saida(produto.Id, deposito.Id, 3, chave));

        Assert.Equal(HttpStatusCode.Created, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal("true", segunda.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.Equal((await primeira.LerAsync<MovimentacaoDto>()).Id, (await segunda.LerAsync<MovimentacaoDto>()).Id);
        Assert.Equal(7, (await _c.SaldoAsync(produto.Id, deposito.Id))!.QuantidadeFisica);
    }

    [Fact]
    public async Task Mesma_chave_com_outro_conteudo_e_recusada()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);
        var chave = Guid.NewGuid().ToString();

        (await _c.Operador.SendAsync(Saida(produto.Id, deposito.Id, 3, chave))).EnsureSuccessStatusCode();
        var divergente = await _c.Operador.SendAsync(Saida(produto.Id, deposito.Id, 4, chave));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, divergente.StatusCode);
        Assert.Equal("idempotencia_divergente", await divergente.CodigoDoProblemaAsync());
    }

    [Fact]
    public async Task Retentativas_simultaneas_com_a_mesma_chave_geram_uma_unica_movimentacao()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);
        var chave = Guid.NewGuid().ToString();

        var respostas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _c.Operador.SendAsync(Saida(produto.Id, deposito.Id, 2, chave))));

        Assert.All(respostas, r => Assert.True(r.IsSuccessStatusCode, $"Status {r.StatusCode}"));
        Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(8, (await _c.SaldoAsync(produto.Id, deposito.Id))!.QuantidadeFisica);
    }
}

[Collection(ColecaoApi.Nome)]
public class ReservaTests(ApiFactory api)
{
    private readonly Cenario _c = new(api);

    [Fact]
    public async Task Reserva_bloqueia_saldo_e_baixa_vira_saida_fisica()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);

        var reserva = await (await _c.Operador.PostAsJsonAsync("/api/reservas",
            new CriarReservaRequest(produto.Id, deposito.Id, 8, "PED-2026-0001", null))).LerAsync<ReservaDto>();

        var saidaBloqueada = await _c.Operador.PostAsJsonAsync("/api/movimentacoes/saida", new SaidaRequest(produto.Id, deposito.Id, 3, null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, saidaBloqueada.StatusCode);

        var baixa = await (await _c.Operador.PostAsync($"/api/reservas/{reserva.Id}/baixar", null)).LerAsync<BaixaReservaDto>();
        Assert.Equal("Baixada", baixa.Reserva.Status);
        Assert.Equal("BaixaReserva", baixa.Movimentacao.Tipo);

        var saldo = await _c.SaldoAsync(produto.Id, deposito.Id);
        Assert.Equal(2, saldo!.QuantidadeFisica);
        Assert.Equal(0, saldo.QuantidadeReservada);

        var cancelarBaixada = await _c.Operador.PostAsync($"/api/reservas/{reserva.Id}/cancelar", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cancelarBaixada.StatusCode);
    }

    [Fact]
    public async Task Reserva_vencida_e_expirada_e_devolve_o_saldo()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();
        await _c.EntradaAsync(produto.Id, deposito.Id, 10);
        var reserva = await (await _c.Operador.PostAsJsonAsync("/api/reservas",
            new CriarReservaRequest(produto.Id, deposito.Id, 4, "PED-2026-0002", ValidadeMinutos: 5))).LerAsync<ReservaDto>();

        api.Relogio.Avancar(TimeSpan.FromMinutes(10));
        await using (var scope = api.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ReservaService>().ExpirarVencidasAsync(lote: 1000, CancellationToken.None);

        var atualizada = await (await _c.Leitor.GetAsync($"/api/reservas/{reserva.Id}")).LerAsync<ReservaDto>();
        Assert.Equal("Expirada", atualizada.Status);
        Assert.Equal(0, (await _c.SaldoAsync(produto.Id, deposito.Id))!.QuantidadeReservada);
    }
}

[Collection(ColecaoApi.Nome)]
public class SegurancaTests(ApiFactory api)
{
    private readonly Cenario _c = new(api);

    [Fact]
    public async Task Sem_token_retorna_401()
    {
        var resposta = await api.CreateClient().GetAsync("/api/produtos");
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Leitor_nao_movimenta_e_operador_nao_ajusta_inventario()
    {
        var produto = await _c.NovoProdutoAsync();
        var deposito = await _c.NovoDepositoAsync();

        var leitor = await _c.Leitor.PostAsJsonAsync("/api/movimentacoes/entrada", new EntradaRequest(produto.Id, deposito.Id, 1, null));
        var operador = await _c.Operador.PostAsJsonAsync("/api/movimentacoes/ajuste", new AjusteRequest(produto.Id, deposito.Id, 1, "Teste"));

        Assert.Equal(HttpStatusCode.Forbidden, leitor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operador.StatusCode);
    }

    [Fact]
    public async Task Health_check_responde_sem_autenticacao()
    {
        var resposta = await api.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Sku_duplicado_retorna_409()
    {
        var produto = await _c.NovoProdutoAsync();
        var resposta = await _c.Admin.PostAsJsonAsync("/api/produtos",
            new Application.Cadastros.CriarProdutoRequest(produto.Sku.ToLowerInvariant(), "Outro", "UN", 0, null));
        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
        Assert.Equal("sku_duplicado", await resposta.CodigoDoProblemaAsync());
    }
}
