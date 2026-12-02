using Estoque.Api.Infra;
using Estoque.Application.Cadastros;

namespace Estoque.Api.Endpoints;

public static class CadastroEndpoints
{
    public static void MapCadastros(this IEndpointRouteBuilder app)
    {
        // ----- Produtos -----
        var produtos = app.MapGroup("/api/produtos").WithTags("Produtos").RequireAuthorization(Politicas.Leitura);

        produtos.MapGet("/", async (string? busca, bool? ativo, int? pagina, int? tamanho, ProdutoService s, CancellationToken ct) =>
        {
            var (p, t) = PaginacaoPadrao.Normalizar(pagina, tamanho);
            return TypedResults.Ok(await s.ListarAsync(busca, ativo, p, t, ct));
        }).WithSummary("Lista produtos com busca por SKU ou nome");

        produtos.MapGet("/{id:guid}", async (Guid id, ProdutoService s, CancellationToken ct) => TypedResults.Ok(await s.ObterAsync(id, ct)));

        produtos.MapPost("/", async (CriarProdutoRequest req, ProdutoService s, CancellationToken ct) =>
        {
            var produto = await s.CriarAsync(req, ct);
            return TypedResults.Created($"/api/produtos/{produto.Id}", produto);
        }).ComValidacao<CriarProdutoRequest>().RequireAuthorization(Politicas.Administracao);

        produtos.MapPut("/{id:guid}", async (Guid id, AtualizarProdutoRequest req, ProdutoService s, CancellationToken ct) =>
            TypedResults.Ok(await s.AtualizarAsync(id, req, ct)))
            .ComValidacao<AtualizarProdutoRequest>().RequireAuthorization(Politicas.Administracao);

        produtos.MapPost("/{id:guid}/inativar", async (Guid id, ProdutoService s, CancellationToken ct) =>
        {
            await s.InativarAsync(id, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization(Politicas.Administracao).WithSummary("Inativa produto (exige saldo zerado)");

        // ----- Depósitos, categorias e fornecedores -----
        var depositos = app.MapGroup("/api/depositos").WithTags("Depósitos").RequireAuthorization(Politicas.Leitura);
        depositos.MapGet("/", async (CadastrosBasicosService s, CancellationToken ct) => TypedResults.Ok(await s.ListarDepositosAsync(ct)));
        depositos.MapPost("/", async (CriarDepositoRequest req, CadastrosBasicosService s, CancellationToken ct) =>
        {
            var deposito = await s.CriarDepositoAsync(req, ct);
            return TypedResults.Created($"/api/depositos/{deposito.Id}", deposito);
        }).ComValidacao<CriarDepositoRequest>().RequireAuthorization(Politicas.Administracao);
        depositos.MapPost("/{id:guid}/inativar", async (Guid id, CadastrosBasicosService s, CancellationToken ct) =>
        {
            await s.InativarDepositoAsync(id, ct);
            return TypedResults.NoContent();
        }).RequireAuthorization(Politicas.Administracao);

        var categorias = app.MapGroup("/api/categorias").WithTags("Categorias").RequireAuthorization(Politicas.Leitura);
        categorias.MapGet("/", async (CadastrosBasicosService s, CancellationToken ct) => TypedResults.Ok(await s.ListarCategoriasAsync(ct)));
        categorias.MapPost("/", async (CriarCategoriaRequest req, CadastrosBasicosService s, CancellationToken ct) =>
        {
            var categoria = await s.CriarCategoriaAsync(req, ct);
            return TypedResults.Created($"/api/categorias/{categoria.Id}", categoria);
        }).ComValidacao<CriarCategoriaRequest>().RequireAuthorization(Politicas.Administracao);

        var fornecedores = app.MapGroup("/api/fornecedores").WithTags("Fornecedores").RequireAuthorization(Politicas.Leitura);
        fornecedores.MapGet("/", async (CadastrosBasicosService s, CancellationToken ct) => TypedResults.Ok(await s.ListarFornecedoresAsync(ct)));
        fornecedores.MapPost("/", async (CriarFornecedorRequest req, CadastrosBasicosService s, CancellationToken ct) =>
        {
            var fornecedor = await s.CriarFornecedorAsync(req, ct);
            return TypedResults.Created($"/api/fornecedores/{fornecedor.Id}", fornecedor);
        }).ComValidacao<CriarFornecedorRequest>().RequireAuthorization(Politicas.Administracao);
    }
}

public static class AuthEndpoints
{
    public sealed record TokenDevRequest(string Usuario, string Perfil);

    /// <summary>
    /// Emissor de token SOMENTE para desenvolvimento/demo: não existe fora do ambiente Development.
    /// Em produção, o token viria de um provedor de identidade (Entra ID, Auth0, Keycloak).
    /// </summary>
    public static void MapAuthDev(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/token-dev", (TokenDevRequest req, OpcoesJwt opcoes, TimeProvider relogio) =>
        {
            if (string.IsNullOrWhiteSpace(req.Usuario) || req.Usuario.Length > 120 || !Perfis.Todos.Contains(req.Perfil))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["perfil"] = [$"Informe um usuário e um perfil entre: {string.Join(", ", Perfis.Todos)}."]
                });
            return Results.Ok(new { accessToken = SegurancaExtensions.EmitirToken(opcoes, req.Usuario.Trim(), req.Perfil, relogio), tokenType = "Bearer" });
        }).WithTags("Autenticação (dev)").AllowAnonymous();
    }
}
