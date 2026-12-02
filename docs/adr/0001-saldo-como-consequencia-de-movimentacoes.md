# ADR 0001 — Saldo como consequência de movimentações imutáveis

**Status:** aceito · **Data:** 2026-12-01

## Contexto
Em estoque, a pergunta "por que o saldo é este?" precisa ter resposta. Editar o saldo diretamente (`UPDATE Saldos SET Quantidade = 42`) apaga essa história.

## Decisão
- O saldo físico só muda por meio de uma `Movimentacao`. Não existe endpoint que altere saldo diretamente.
- Toda movimentação usa a mesma convenção: a quantidade (sempre positiva) **sai** do depósito de origem e **entra** no de destino. Entrada só tem destino, saída só tem origem, transferência tem os dois.
- Movimentações são imutáveis. Correção = **estorno** (nova movimentação com origem e destino invertidos, apontando para a original). Um índice único filtrado garante um estorno por movimentação.
- O saldo é materializado na tabela `Saldos` para leitura rápida, mas é sempre recalculável:
  `físico(depósito) = Σ quantidade onde destino = depósito − Σ quantidade onde origem = depósito`.
- O endpoint `GET /api/saldos/conciliacao/{produtoId}` e um teste de integração comparam os dois valores.

## Consequências
- Auditoria completa e conciliação triviais.
- O extrato cresce indefinidamente; com volume alto, entram particionamento por data ou snapshots periódicos de saldo.
- Reservas não geram movimentação (não mexem no físico); só a baixa da reserva gera.
