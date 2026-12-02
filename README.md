# Estoque API

[![CI](https://github.com/johnatan-flores/estoque-api/actions/workflows/ci.yml/badge.svg)](https://github.com/johnatan-flores/estoque-api/actions/workflows/ci.yml)

Gestão de estoque multi-depósito em que **o saldo nunca é editado diretamente**: ele é sempre consequência de movimentações registradas. O núcleo é a API (modelagem de domínio, consistência sob concorrência e testes contra um banco real); o painel Angular é a forma de operar e consultar o estoque.

**Stack:** .NET 10 (LTS) · ASP.NET Core Minimal APIs · EF Core 10 · SQL Server 2022 · Angular 22 · xUnit · Vitest · Testcontainers · Docker · nginx · GitHub Actions

![Painel: saldos por produto e depósito, com alerta de reposição](docs/telas/saldos.png)

## O que ele resolve

| Problema real de estoque | Como o projeto trata |
| --- | --- |
| "Por que o saldo é 42?" | Todo saldo é recalculável a partir do extrato; há endpoint e teste de conciliação |
| Duas vendas simultâneas da última unidade | Concorrência otimista (`rowversion`) + reexecução das regras; testado com 50 requisições paralelas |
| Cliente reenvia a requisição após timeout | `Idempotency-Key` gravada na mesma transação da movimentação |
| Lançamento errado | Movimentação imutável; correção por estorno (uma única vez, garantido por índice) |
| Pedido separado mas ainda não faturado | Reserva bloqueia o saldo disponível; baixa vira saída física; expira sozinha |
| Transferência pela metade | Saída e entrada no mesmo `SaveChanges` (uma transação) |

## Rodando em um comando

Pré-requisito: Docker.

```bash
cp .env.example .env      # troque a senha e a chave JWT
docker compose up --build
```

- **Painel:** http://localhost:4200 (escolha um usuário e um perfil na tela de login de demonstração)
- Swagger: http://localhost:8080/swagger
- Health check: http://localhost:8080/health
- Token de desenvolvimento: `POST /api/auth/token-dev` com `{ "usuario": "ana", "perfil": "Admin" }` (perfis: `Admin`, `Operador`, `Leitor`). Esse endpoint só existe no ambiente Development.
- O banco sobe com dados de exemplo **fictícios** (2 depósitos, 4 produtos, entradas iniciais).
- Exemplos prontos de requisição: [`src/Estoque.Api/Estoque.Api.http`](src/Estoque.Api/Estoque.Api.http).

## Painel Angular

| Movimentação com saldo ao vivo | Extrato com estorno |
| --- | --- |
| ![Formulário de saída recusada por saldo insuficiente](docs/telas/movimentacao.png) | ![Extrato com movimentação estornada](docs/telas/extrato.png) |

- **Saldos:** indicadores, alerta de reposição (disponível abaixo do mínimo) e tabela filtrável por depósito.
- **Produtos:** busca paginada no servidor; cadastro e inativação para o perfil Admin, com erros de validação da API exibidos no campo.
- **Nova movimentação:** entrada, saída, transferência e ajuste de inventário; mostra o saldo do produto em cada depósito e prevê o efeito antes de enviar.
- **Extrato:** filtros por produto, depósito, tipo e período; estorno com motivo obrigatório.
- **Idempotência no front:** cada operação gera uma `Idempotency-Key`; reenvios (duplo clique, falha de rede) reutilizam a chave e a API devolve a movimentação original em vez de lançar outra.
- **Perfis:** o menu e as rotas se adaptam a Admin, Operador e Leitor. A API continua validando tudo; o front só evita telas inúteis.
- Tema claro e escuro conforme o sistema, layout responsivo e navegável por teclado.

Detalhes de arquitetura e desenvolvimento em [`web/README.md`](web/README.md).

<img src="docs/telas/celular-tema-escuro.png" alt="Painel no celular, tema escuro, perfil Leitor" width="260">

### Sem Docker para a API (desenvolvimento)

```bash
dotnet user-secrets init --project src/Estoque.Api
dotnet user-secrets --project src/Estoque.Api set "ConnectionStrings:Estoque" "Server=localhost;Database=Estoque;User Id=sa;Password=<sua-senha>;TrustServerCertificate=True"
dotnet user-secrets --project src/Estoque.Api set "Jwt:Chave" "$(openssl rand -base64 48)"
dotnet run --project src/Estoque.Api -- --Database:AplicarMigracoes=true --Database:PopularDadosExemplo=true
```

## Arquitetura

```mermaid
flowchart LR
    U[Navegador] --> N[nginx + painel Angular]
    N -->|/api, JWT| API
    C[Swagger / clientes] -->|JWT| API
    subgraph API[Estoque.Api]
        E[Endpoints + validação] --> S
        W[Worker: expira reservas] --> S
    end
    subgraph APP[Estoque.Application]
        S[Casos de uso<br/>retry de concorrência<br/>idempotência]
    end
    subgraph DOM[Estoque.Domain]
        D[Saldo · Movimentacao · Reserva<br/>regras de negócio]
    end
    subgraph INF[Estoque.Infrastructure]
        EF[EF Core + migrations]
    end
    S --> D
    S --> EF
    EF --> DB[(SQL Server)]
```

| Projeto | Responsabilidade | Depende de |
| --- | --- | --- |
| `Estoque.Domain` | Entidades e regras de negócio | nada |
| `Estoque.Application` | Casos de uso, validação de entrada, retry de concorrência | Domain, EF Core (abstração) |
| `Estoque.Infrastructure` | `DbContext`, mapeamentos, índices, migrations, dados de exemplo | Application |
| `Estoque.Api` | Endpoints, JWT, ProblemDetails, logs, health check, worker | Infrastructure |

Decisões e trade-offs estão em [`docs/adr`](docs/adr):
[0001 saldo como consequência](docs/adr/0001-saldo-como-consequencia-de-movimentacoes.md) ·
[0002 camadas](docs/adr/0002-camadas-e-acesso-a-dados.md) ·
[0003 concorrência e idempotência](docs/adr/0003-concorrencia-e-idempotencia.md) ·
[0004 índices](docs/adr/0004-indices.md)

## Regras de negócio e onde estão testadas

| Regra | Implementação | Teste |
| --- | --- | --- |
| Saída/reserva nunca deixa o disponível negativo (disponível = físico − reservado) | `Saldo.Sair`, `Saldo.Reservar` + check constraint | `SaldoTests`, `Saida_acima_do_disponivel_retorna_422_com_codigo` |
| Duas saídas simultâneas não vendem o mesmo saldo | `RowVersion` + `Concorrencia.ExecutarAsync` | `Cinquenta_saidas_simultaneas_sobre_saldo_10_resultam_em_exatamente_10_sucessos` |
| Transferência é atômica | `MovimentacaoService.RegistrarTransferenciaAsync` | `Transferencia_sem_saldo_nao_altera_nenhum_deposito` |
| Movimentação é imutável; correção por estorno, uma vez só | `Movimentacao.Estornar` + índice único filtrado | `Estorno_so_pode_acontecer_uma_vez_mesmo_em_paralelo` |
| Saldo é recalculável pelo extrato | Convenção origem/destino | `Saldo_fisico_e_recalculavel_a_partir_do_extrato`, `Fluxo_completo_...` |
| Ajuste de inventário exige motivo e usuário, perfil Admin | `Movimentacao.Ajuste`, política `Administracao` | `MovimentacaoTests`, `SegurancaTests` |
| Reenvio com a mesma `Idempotency-Key` não duplica | Índice único + hash da requisição | `IdempotenciaTests` (inclusive 10 reenvios paralelos) |
| Reserva vencida expira e devolve o saldo | `Reserva.Expirar` + `ExpiradorDeReservas` | `Reserva_vencida_e_expirada_e_devolve_o_saldo` |
| Produto/depósito só inativa com saldo zerado | `ProdutoService.InativarAsync` | — |

## Endpoints

| Método | Rota | Perfil |
| --- | --- | --- |
| `GET/POST` | `/api/produtos` · `PUT /api/produtos/{id}` · `POST /api/produtos/{id}/inativar` | leitura: todos · escrita: Admin |
| `GET/POST` | `/api/depositos`, `/api/categorias`, `/api/fornecedores` | leitura: todos · escrita: Admin |
| `POST` | `/api/movimentacoes/entrada`, `/saida`, `/transferencia`, `/{id}/estorno` | Operador, Admin |
| `POST` | `/api/movimentacoes/ajuste` | Admin |
| `GET` | `/api/movimentacoes` (filtros: produto, depósito, tipo, período; paginado) | todos |
| `GET` | `/api/saldos`, `/api/saldos/abaixo-do-minimo`, `/api/saldos/conciliacao/{produtoId}` | todos |
| `POST` | `/api/reservas`, `/api/reservas/{id}/baixar`, `/api/reservas/{id}/cancelar` | Operador, Admin |

Erros seguem ProblemDetails (RFC 9457) com um campo `codigo` estável (`saldo_insuficiente`, `sku_duplicado`, `idempotencia_divergente`...): 400 validação, 404 não encontrado, 409 conflito, 422 regra de negócio.

## Testes

```bash
dotnet test                                   # API; requer Docker para os testes de integração
cd web && npm ci && npx ng test --watch=false # painel
```

- **27 unitários** no domínio, sem banco.
- **16 de integração** com a API real e SQL Server em container (Testcontainers), incluindo concorrência e idempotência.
- **19 no painel** (Vitest): regras do formulário de movimentação, leitura do JWT, interceptor de autenticação e tradução do ProblemDetails.
- Cobertura medida localmente: Domain 84% (só unitários), Application 80% e Api 66% (integração).

## Segurança

- Nenhum segredo no repositório: `.env` (fora do Git) no Docker, User Secrets em desenvolvimento e **Azure Key Vault** em produção (`KeyVault:Uri`; segredos `ConnectionStrings--Estoque` e `Jwt--Chave`, autenticação via `DefaultAzureCredential`/Managed Identity).
- A API não sobe sem `Jwt:Chave` de pelo menos 32 bytes.
- Erros 500 não expõem detalhes internos; logs estruturados (Serilog) com `X-Correlation-Id` propagado.
- Painel servido pelo nginx na mesma origem da API (sem CORS), com Content-Security-Policy, `X-Frame-Options` e token guardado em `sessionStorage` (some ao fechar a aba).
- Dados de exemplo são fictícios. Não use dump de produção sem mascaramento.

## Próximos passos

- [ ] Telas de reservas e de cadastro de depósitos, categorias e fornecedores no painel
- [ ] Busca de produto com autocomplete (hoje o painel carrega até 200 produtos nos seletores)
- [ ] Custo médio ponderado por produto
- [ ] Lotes e validade com saída FEFO
- [ ] Importação de entradas por CSV com relatório de erros por linha
- [ ] Alerta de estoque mínimo publicado em fila (Azure Service Bus) e consumido por um worker
- [ ] Teste de carga (k6) e análise de plano de execução com 1 milhão de movimentações
