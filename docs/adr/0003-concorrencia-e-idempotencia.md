# ADR 0003 — Concorrência otimista e idempotência no banco

**Status:** aceito · **Data:** 2026-12-01

## Contexto
Duas requisições simultâneas de saída sobre o mesmo saldo não podem vender a mesma unidade. Clientes com rede instável reenviam requisições, e um reenvio não pode baixar o estoque duas vezes.

## Decisão
**Concorrência:** `Saldos.RowVersion` (`rowversion` do SQL Server) como token de concorrência otimista. Quando o `UPDATE` encontra outra versão, o EF lança `DbUpdateConcurrencyException`; o caso de uso descarta o estado, espera um intervalo aleatório curto (jitter) e **reexecuta as regras** com o saldo atualizado, até 15 tentativas. Esgotadas, responde 409.

**Defesa em profundidade:** check constraints no banco (`QuantidadeFisica >= 0`, `QuantidadeReservada <= QuantidadeFisica`). Se uma regra falhar no código, o banco recusa.

**Idempotência:** o cabeçalho `Idempotency-Key` é gravado na própria movimentação, com índice único filtrado e o hash SHA-256 da requisição. Assim, a chave e o efeito são gravados na mesma transação:
- mesma chave e mesmo conteúdo → 200 com a movimentação original e `Idempotency-Replayed: true`;
- mesma chave e conteúdo diferente → 422 `idempotencia_divergente`;
- duas requisições simultâneas com a mesma chave → uma grava, a outra viola o índice único, reexecuta e devolve a resposta repetida.

## Alternativas consideradas
- **Lock pessimista** (`UPDLOCK`): determinístico, mas serializa leituras e exige SQL específico.
- **Tabela separada de chaves de idempotência:** mais genérica, mas exige transação explícita para não gravar o efeito sem a chave (ou o contrário).

## Consequências
- Teste de integração: 50 saídas paralelas sobre saldo 10 resultam em exatamente 10 sucessos e saldo 0.
- Sob contenção extrema no mesmo item, algumas requisições recebem 409 e devem tentar de novo.
