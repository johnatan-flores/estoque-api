# ADR 0002 — Camadas e acesso a dados sem repositório genérico

**Status:** aceito · **Data:** 2026-12-01

## Contexto
Clean Architecture costuma vir acompanhada de repositórios genéricos e de mediator (MediatR). Para um serviço deste tamanho, isso adiciona indireção sem ganho.

## Decisão
- Quatro projetos: `Domain` (regras, sem dependências), `Application` (casos de uso), `Infrastructure` (EF Core, SQL Server), `Api` (HTTP, auth, logs).
- `Application` depende de uma porta `IAppDbContext` que expõe `DbSet`s. O `Domain` continua sem referência a EF.
- Casos de uso são serviços simples (`MovimentacaoService`, `ReservaService`...), sem mediator. O MediatR passou a ter licenciamento comercial em 2025, e o ganho aqui seria só organizacional.
- Regras de negócio ficam nas entidades (`Saldo.Sair`, `Reserva.Baixar`...). Validação de formato da requisição fica em FluentValidation, aplicada por um filtro de endpoint.

## Consequências
- Menos código e menos arquivos para navegar; queries LINQ ficam visíveis no caso de uso.
- `Application` fica acoplada ao modelo de consulta do EF Core. Trocar de ORM exigiria mudar os serviços — risco aceito.
