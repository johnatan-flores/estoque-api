# ADR 0004 — Índices orientados às consultas

**Status:** aceito · **Data:** 2026-12-01

| Índice | Consulta atendida |
| --- | --- |
| `Movimentacoes (ProdutoId, CriadoEm DESC) INCLUDE (Tipo, Quantidade, DepositoOrigemId, DepositoDestinoId)` | Extrato por produto, mais recente primeiro, e conciliação sem lookup na tabela |
| `Movimentacoes (DepositoOrigemId, CriadoEm)` e `(DepositoDestinoId, CriadoEm)` | Extrato por depósito |
| `Movimentacoes (ChaveIdempotencia)` único, filtrado `IS NOT NULL` | Idempotência (ADR 0003) |
| `Movimentacoes (MovimentacaoEstornadaId)` único, filtrado | Um estorno por movimentação |
| `Movimentacoes (ReservaId)` único, filtrado | Uma baixa por reserva |
| `Saldos` PK `(ProdutoId, DepositoId)` | Leitura e atualização de saldo |
| `Reservas (Status, ExpiraEm)` | Worker que expira reservas vencidas |
| `Produtos (Sku)` único | Busca e unicidade de SKU |

Chaves primárias usam `Guid.CreateVersion7()` (ordenado por tempo), o que reduz fragmentação no índice clusterizado em relação a GUIDs aleatórios.

Para validar com dados: popular 1 milhão de movimentações e conferir o plano de execução do extrato (`SET STATISTICS IO ON`).
