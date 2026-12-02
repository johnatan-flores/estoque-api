using System.Security.Claims;
using System.Text;
using Estoque.Application;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Estoque.Api.Infra;

public static class Perfis
{
    public const string Admin = "Admin";
    public const string Operador = "Operador";
    public const string Leitor = "Leitor";
    public static readonly string[] Todos = [Admin, Operador, Leitor];
}

public static class Politicas
{
    public const string Leitura = nameof(Leitura);           // qualquer perfil
    public const string Operacao = nameof(Operacao);         // movimentações e reservas
    public const string Administracao = nameof(Administracao); // cadastros e ajustes de inventário
}

public sealed class OpcoesJwt
{
    public string Emissor { get; set; } = "estoque-api";
    public string Audiencia { get; set; } = "estoque-api";
    /// <summary>Segredo de assinatura. Vem de User Secrets, variável de ambiente ou Key Vault — nunca do repositório.</summary>
    public string Chave { get; set; } = "";
    public int ValidadeMinutos { get; set; } = 60;

    public SymmetricSecurityKey ChaveDeAssinatura()
    {
        if (Encoding.UTF8.GetByteCount(Chave) < 32)
            throw new InvalidOperationException("Jwt:Chave ausente ou curta (mínimo 32 bytes). Configure via User Secrets ou Key Vault.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Chave));
    }
}

public static class SegurancaExtensions
{
    public static IServiceCollection AddSeguranca(this IServiceCollection services, IConfiguration configuration)
    {
        var opcoes = configuration.GetSection("Jwt").Get<OpcoesJwt>() ?? new OpcoesJwt();
        var chave = opcoes.ChaveDeAssinatura(); // falha rápido na subida se o segredo não estiver configurado
        services.AddSingleton(opcoes);

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = opcoes.Emissor,
                ValidAudience = opcoes.Audiencia,
                IssuerSigningKey = chave,
                NameClaimType = JwtRegisteredClaimNames.Sub,
                RoleClaimType = "role",
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(Politicas.Leitura, p => p.RequireRole(Perfis.Todos))
            .AddPolicy(Politicas.Operacao, p => p.RequireRole(Perfis.Admin, Perfis.Operador))
            .AddPolicy(Politicas.Administracao, p => p.RequireRole(Perfis.Admin));

        services.AddHttpContextAccessor();
        services.AddScoped<IUsuarioAtual, UsuarioAtual>();
        return services;
    }

    public static string EmitirToken(OpcoesJwt opcoes, string usuario, string perfil, TimeProvider relogio)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = opcoes.Emissor,
            Audience = opcoes.Audiencia,
            IssuedAt = agora,
            NotBefore = agora,
            Expires = agora.AddMinutes(opcoes.ValidadeMinutos),
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = usuario, ["role"] = perfil },
            SigningCredentials = new SigningCredentials(opcoes.ChaveDeAssinatura(), SecurityAlgorithms.HmacSha256)
        });
    }
}

/// <summary>Usuário autenticado da requisição; "sistema" para processos em background.</summary>
internal sealed class UsuarioAtual(IHttpContextAccessor acessor) : IUsuarioAtual
{
    public string Nome => acessor.HttpContext?.User.Identity?.Name
        ?? acessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
        ?? "sistema";
}
