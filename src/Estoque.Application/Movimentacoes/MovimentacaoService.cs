using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Estoque.Domain;
using Estoque.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace Estoque.Application.Movimentacoes;

public sealed class MovimentacaoService(IAppDbContext db, IUsuarioAtual usuario, TimeProvider relogio)
{
    public Task<ResultadoMovimentacao> RegistrarEntradaAsync(EntradaRequest req, string? chaveIdempotencia, CancellationToken ct) =>
        Registrar(req, chaveIdempotencia, async agora =>
        {
            await ProdutoAtivoAsync(req.ProdutoId, ct);
            await DepositoAtivoAsync(req.DepositoId, ct);
            if (req.FornecedorId is { } fornecedorId && !await db.Fornecedores.AnyAsync(f => f.Id == fornecedorId, ct))
                throw new NaoEncontradoException("Fornecedor", fornecedorId);

            var mov = Movimentacao.Entrada(req.ProdutoId, req.DepositoId, req.Quantidade, req.FornecedorId, usuario.Nome, agora);
            mov.AplicarEm(null, await ObterOuCriarSaldoAsync(req.ProdutoId, req.DepositoId, ct));
            return mov;
        }, ct);

    public Task<ResultadoMovimentacao> RegistrarSaidaAsync(SaidaRequest req, string? chaveIdempotencia, CancellationToken ct) =>
        Registrar(req, chaveIdempotencia, async agora =>
        {
            await ProdutoAtivoAsync(req.ProdutoId, ct);
            await DepositoAtivoAsync(req.DepositoId, ct);
            var mov = Movimentacao.Saida(req.ProdutoId, req.DepositoId, req.Quantidade, req.Motivo, usuario.Nome, agora);
            mov.AplicarEm(await ObterOuCriarSaldoAsync(req.ProdutoId, req.DepositoId, ct), null);
            return mov;
        }, ct);

    /// <summary>Atômica: os dois saldos e a movimentação são gravados no mesmo SaveChanges (uma transação).</summary>
    public Task<ResultadoMovimentacao> RegistrarTransferenciaAsync(TransferenciaRequest req, string? chaveIdempotencia, CancellationToken ct) =>
        Registrar(req, chaveIdempotencia, async agora =>
        {
            await ProdutoAtivoAsync(req.ProdutoId, ct);
            await DepositoAtivoAsync(req.DepositoOrigemId, ct);
            await DepositoAtivoAsync(req.DepositoDestinoId, ct);
            var mov = Movimentacao.Transferencia(req.ProdutoId, req.DepositoOrigemId, req.DepositoDestinoId, req.Quantidade, usuario.Nome, agora);
            mov.AplicarEm(
                await ObterOuCriarSaldoAsync(req.ProdutoId, req.DepositoOrigemId, ct),
                await ObterOuCriarSaldoAsync(req.ProdutoId, req.DepositoDestinoId, ct));
            return mov;
        }, ct);

    public Task<ResultadoMovimentacao> RegistrarAjusteAsync(AjusteRequest req, string? chaveIdempotencia, CancellationToken ct) =>
        Registrar(req, chaveIdempotencia, async agora =>
        {
            await ProdutoAtivoAsync(req.ProdutoId, ct);
            await DepositoAtivoAsync(req.DepositoId, ct);
            var saldo = await ObterOuCriarSaldoAsync(req.ProdutoId, req.DepositoId, ct);
            var diferenca = saldo.AjustarPara(req.QuantidadeContada);
            return Movimentacao.Ajuste(req.ProdutoId, req.DepositoId, diferenca, req.Motivo, usuario.Nome, agora);
        }, ct);

    public Task<ResultadoMovimentacao> EstornarAsync(Guid movimentacaoId, EstornoRequest req, string? chaveIdempotencia, CancellationToken ct) =>
        Registrar(new { movimentacaoId, req }, chaveIdempotencia, async agora =>
        {
            var original = await db.Movimentacoes.AsNoTracking().FirstOrDefaultAsync(m => m.Id == movimentacaoId, ct)
                ?? throw new NaoEncontradoException("Movimentação", movimentacaoId);
            if (await db.Movimentacoes.AnyAsync(m => m.MovimentacaoEstornadaId == movimentacaoId, ct))
                throw new RegraDeNegocioException("movimentacao_ja_estornada", "Esta movimentação já foi estornada.");

            var estorno = original.Estornar(req.Motivo, usuario.Nome, agora);
            estorno.AplicarEm(
                estorno.DepositoOrigemId is { } o ? await ObterOuCriarSaldoAsync(estorno.ProdutoId, o, ct) : null,
                estorno.DepositoDestinoId is { } d ? await ObterOuCriarSaldoAsync(estorno.ProdutoId, d, ct) : null);
            return estorno;
        }, ct);

    public async Task<MovimentacaoDto> ObterAsync(Guid id, CancellationToken ct)
    {
        var mov = await db.Movimentacoes.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new NaoEncontradoException("Movimentação", id);
        return MovimentacaoDto.De(mov);
    }

    /// <summary>Extrato paginado, mais recentes primeiro (índice ProdutoId + CriadoEm).</summary>
    public async Task<Pagina<MovimentacaoDto>> ExtratoAsync(FiltroExtrato filtro, CancellationToken ct)
    {
        var consulta = db.Movimentacoes.AsNoTracking();
        if (filtro.ProdutoId is { } produtoId) consulta = consulta.Where(m => m.ProdutoId == produtoId);
        if (filtro.DepositoId is { } depositoId)
            consulta = consulta.Where(m => m.DepositoOrigemId == depositoId || m.DepositoDestinoId == depositoId);
        if (filtro.Tipo is { } tipo) consulta = consulta.Where(m => m.Tipo == tipo);
        if (filtro.De is { } de) consulta = consulta.Where(m => m.CriadoEm >= de);
        if (filtro.Ate is { } ate) consulta = consulta.Where(m => m.CriadoEm < ate);

        var pagina = await consulta.OrderByDescending(m => m.CriadoEm).ThenByDescending(m => m.Id)
            .PaginarAsync(filtro.Pagina, filtro.Tamanho, ct);
        return new Pagina<MovimentacaoDto>(pagina.Itens.Select(MovimentacaoDto.De).ToList(), pagina.NumeroPagina, pagina.TamanhoPagina, pagina.Total);
    }

    // Fluxo comum: idempotência → regra de negócio → gravação, tudo dentro do retry de concorrência.
    private Task<ResultadoMovimentacao> Registrar(object requisicao, string? chave, Func<DateTimeOffset, Task<Movimentacao>> operacao, CancellationToken ct) =>
        Concorrencia.ExecutarAsync(db, async () =>
        {
            var hash = chave is null ? null : HashDe(requisicao);
            if (chave is not null)
            {
                var anterior = await db.Movimentacoes.AsNoTracking().FirstOrDefaultAsync(m => m.ChaveIdempotencia == chave, ct);
                if (anterior is not null)
                {
                    if (anterior.HashRequisicao != hash)
                        throw new RegraDeNegocioException("idempotencia_divergente",
                            "Esta Idempotency-Key já foi usada com outro conteúdo. Gere uma nova chave para uma nova operação.");
                    return new ResultadoMovimentacao(MovimentacaoDto.De(anterior), Repetida: true);
                }
            }

            var mov = await operacao(relogio.GetUtcNow());
            if (chave is not null) mov.DefinirIdempotencia(chave, hash!);
            db.Movimentacoes.Add(mov);
            await db.SaveChangesAsync(ct);
            return new ResultadoMovimentacao(MovimentacaoDto.De(mov), Repetida: false);
        }, ct);

    private async Task ProdutoAtivoAsync(Guid id, CancellationToken ct)
    {
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NaoEncontradoException("Produto", id);
        produto.GarantirAtivo();
    }

    private async Task DepositoAtivoAsync(Guid id, CancellationToken ct)
    {
        var deposito = await db.Depositos.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new NaoEncontradoException("Depósito", id);
        deposito.GarantirAtivo();
    }

    private async Task<Saldo> ObterOuCriarSaldoAsync(Guid produtoId, Guid depositoId, CancellationToken ct)
    {
        var saldo = await db.Saldos.FirstOrDefaultAsync(s => s.ProdutoId == produtoId && s.DepositoId == depositoId, ct);
        if (saldo is not null) return saldo;
        saldo = Saldo.Novo(produtoId, depositoId);
        db.Saldos.Add(saldo);
        return saldo;
    }

    private static string HashDe(object requisicao) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requisicao.GetType().Name + JsonSerializer.Serialize(requisicao))));
}
