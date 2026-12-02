# Painel Estoque (Angular)

Interface web da [Estoque API](../README.md): saldos, produtos, nova movimentação e extrato com estorno.

**Stack:** Angular 22 (standalone, zoneless, signals) · TypeScript 6 · Vitest · nginx

## Rodando

Com Docker, a partir da raiz do repositório: `docker compose up --build` e abra http://localhost:4200.

Em desenvolvimento, com a API rodando em `http://localhost:8080`:

```bash
npm ci
npm start            # http://localhost:4200, com proxy de /api para a porta 8080
npx ng test          # testes em modo watch
npx ng build         # build de produção em dist/web/browser
```

O login de demonstração usa `POST /api/auth/token-dev`, que só existe com a API em ambiente Development.

## Estrutura

```
src/app/
├── core/                  # infraestrutura compartilhada
│   ├── modelos.ts         # contratos espelhando os DTOs da API
│   ├── estoque-api.service.ts
│   ├── auth.service.ts    # sessão a partir do JWT (sessionStorage)
│   ├── http.ts            # interceptor, guards por perfil, leitura de ProblemDetails
│   ├── catalogo.service.ts# cache de produtos e depósitos (selects e nomes no extrato)
│   └── avisos.service.ts  # notificações
├── layout/shell.ts        # topo, navegação por perfil
└── paginas/               # uma rota por arquivo, todas com lazy loading
    ├── login.ts
    ├── saldos.ts
    ├── produtos.ts
    ├── movimentar.ts
    ├── movimentacao-form.ts  # regras puras do formulário (testadas)
    └── extrato.ts
```

## Decisões

| Decisão | Motivo |
| --- | --- |
| Caminhos relativos `/api/...` | Em dev o proxy do Angular encaminha; no Docker o nginx. Mesma origem, sem CORS. |
| Signals e componentes standalone, sem zone.js | Padrão atual do Angular; estado local simples e detecção de mudanças previsível. |
| Regras do formulário em funções puras (`movimentacao-form.ts`) | Testáveis sem DOM e espelhando os validadores da API. |
| `Idempotency-Key` gerada por operação | Reenvio da mesma operação não duplica lançamento; a chave só muda após sucesso. |
| Erros exibidos a partir do ProblemDetails | A mensagem e os erros por campo vêm da API, que é a fonte das regras. |
| Perfis no front só escondem telas | A autorização real é da API; o front evita mostrar o que o usuário não pode usar. |
| Sem CSS crítico inline no build | O script inline que ele gera seria bloqueado pela Content-Security-Policy do nginx. |

## Limitações conhecidas

- Os seletores carregam até 200 produtos (limite de página da API). Acima disso, o próximo passo é autocomplete com busca no servidor.
- Reservas e cadastros de depósito, categoria e fornecedor existem na API, mas ainda não têm tela.
