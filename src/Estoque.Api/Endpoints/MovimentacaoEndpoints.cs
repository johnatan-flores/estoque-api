using Estoque.Api.Infra;
using Estoque.Application;
using Estoque.Application.Movimentacoes;
using Estoque.Domain;
using Estoque.Domain.Comum;
using Microsoft.AspNetCore.Mvc;

namespace Estoque.Api.Endpoints;

public static class MovimentacaoEndpoints
{
    private const string CabecalhoIdempotencia = "Idempotency-Key";

    public static void MapMovimentacoes(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/api/movimentacoes").WithTags("Movimentações").RequireAuthorization(Politicas.Operacao);

        grupo.MapPost("/entrada", (EntradaRequest req, [FromHeader(Name = CabecalhoIdempotencia)] string? chave, MovimentacaoService s, HttpContext http, CancellationToken ct) =>
            Responder(http, s.RegistrarEntradaAsync(req, Chave(chave), ct)))
            .ComValidacao<EntradaRequest>().WithSummary("Registra entrada de mercadoria (soma ao saldo físico)");

        grupo.MapPost("/saida", (SaidaRequest req, [FromHeader(Name = CabecalhoIdempotencia)] string? chave, MovimentacaoService s, HttpContext http, CancellationToken ct) =>
            Responder(http, s.RegistrarSaidaAsync(req, Chave(chave), ct)))
            .ComValidacao<SaidaRequest>().WithSummary("Registra saída; recusa se o disponível for insuficiente");

        grupo.MapPost("/transferencia", (TransferenciaRequest req, [FromHeader(Name = CabecalhoIdempotencia)] string? chave, MovimentacaoService s, HttpContext http, CancellationToken ct) =>
            Responder(http, s.RegistrarTransferenciaAsync(req, Chave(chave), ct)))
            .ComValidacao<TransferenciaRequest>().WithSummary("Transfere entre depósitos de forma atômica");

        grupo.MapPost("/ajuste", (AjusteRequest req, [FromHeader(Name = CabecalhoIdempotencia)] string? chave, MovimentacaoService s, HttpContext http, CancellationToken ct) =>
            Responder(http, s.RegistrarAjusteAsync(req, Chave(chave), ct)))
            .ComValidacao<AjusteRequest>().RequireAuthorization(Politicas.Administracao)
            .WithSummary("Ajuste de inventário a partir da quantidade contada (exige motivo)");

        grupo.MapPost("/{id:guid}/estorno", (Guid id, EstornoRequest req, [FromHeader(Name = CabecalhoIdempotencia)] string? chave, MovimentacaoService s, HttpContext http, CancellationToken ct) =>
            Responder(http, s.EstornarAsync(id, req, Chave(chave), ct)))
            .ComValidacao<EstornoRequest>().WithSummary("Estorna uma movimentação (registro imutável, correção por lançamento inverso)");

        var leitura = app.MapGroup("/api/movimentacoes").WithTags("Movimentações").RequireAuthorization(Politicas.Leitura);

        leitura.MapGet("/", async ([AsParameters] ConsultaExtrato q, MovimentacaoService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ExtratoAsync(new FiltroExtrato(q.ProdutoId, q.DepositoId, q.Tipo, q.De, q.Ate, q.Pagina ?? 1, q.Tamanho ?? 50), ct)))
            .WithSummary("Extrato de movimentações com filtros e paginação");

        leitura.MapGet("/{id:guid}", async (Guid id, MovimentacaoService s, CancellationToken ct) => TypedResults.Ok(await s.ObterAsync(id, ct)))
            .WithName("ObterMovimentacao");
    }

    private static async Task<IResult> Responder(HttpContext http, Task<ResultadoMovimentacao> operacao)
    {
        var resultado = await operacao;
        if (resultado.Repetida)
        {
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return TypedResults.Ok(resultado.Movimentacao);
        }
        return TypedResults.Created($"/api/movimentacoes/{resultado.Movimentacao.Id}", resultado.Movimentacao);
    }

    private static string? Chave(string? chave)
    {
        if (chave is null) return null;
        chave = chave.Trim();
        if (chave.Length is 0 or > 100)
            throw new RegraDeNegocioException("idempotency_key_invalida", "O cabeçalho Idempotency-Key deve ter entre 1 e 100 caracteres.");
        return chave;
    }

    public sealed record ConsultaExtrato(Guid? ProdutoId, Guid? DepositoId, TipoMovimentacao? Tipo, DateTimeOffset? De, DateTimeOffset? Ate, int? Pagina, int? Tamanho);
}

public static class SaldoEReservaEndpoints
{
    public static void MapSaldosEReservas(this IEndpointRouteBuilder app)
    {
        var saldos = app.MapGroup("/api/saldos").WithTags("Saldos").RequireAuthorization(Politicas.Leitura);

        saldos.MapGet("/", async (Guid? produtoId, Guid? depositoId, Application.Saldos.SaldoService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ConsultarAsync(produtoId, depositoId, ct)))
            .WithSummary("Saldo físico, reservado e disponível por produto e depósito");

        saldos.MapGet("/abaixo-do-minimo", async (Application.Saldos.SaldoService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AbaixoDoMinimoAsync(ct)))
            .WithSummary("Alerta: produtos com disponível total abaixo do estoque mínimo");

        saldos.MapGet("/conciliacao/{produtoId:guid}", async (Guid produtoId, Application.Saldos.SaldoService s, CancellationToken ct) =>
            TypedResults.Ok(await s.ConciliarAsync(produtoId, ct)))
            .WithSummary("Compara o saldo gravado com o recalculado a partir do extrato");

        var reservas = app.MapGroup("/api/reservas").WithTags("Reservas").RequireAuthorization(Politicas.Operacao);

        reservas.MapPost("/", async (Application.Reservas.CriarReservaRequest req, Application.Reservas.ReservaService s, CancellationToken ct) =>
        {
            var reserva = await s.CriarAsync(req, ct);
            return TypedResults.Created($"/api/reservas/{reserva.Id}", reserva);
        }).ComValidacao<Application.Reservas.CriarReservaRequest>().WithSummary("Reserva saldo para um pedido");

        reservas.MapPost("/{id:guid}/baixar", async (Guid id, Application.Reservas.ReservaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.BaixarAsync(id, ct))).WithSummary("Converte a reserva em saída física");

        reservas.MapPost("/{id:guid}/cancelar", async (Guid id, Application.Reservas.ReservaService s, CancellationToken ct) =>
            TypedResults.Ok(await s.CancelarAsync(id, ct))).WithSummary("Cancela a reserva e devolve o saldo");

        // Políticas de grupo e de endpoint se somam (AND); por isso a leitura fica num grupo próprio.
        app.MapGroup("/api/reservas").WithTags("Reservas").RequireAuthorization(Politicas.Leitura)
            .MapGet("/{id:guid}", async (Guid id, Application.Reservas.ReservaService s, CancellationToken ct) =>
                TypedResults.Ok(await s.ObterAsync(id, ct)));
    }
}

public static class PaginacaoPadrao
{
    public static (int Pagina, int Tamanho) Normalizar(int? pagina, int? tamanho) =>
        (pagina ?? 1, Math.Min(tamanho ?? 50, PaginacaoExtensions.TamanhoMaximo));
}
