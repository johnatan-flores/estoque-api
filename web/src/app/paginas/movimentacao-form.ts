import { NovaMovimentacao } from '../core/modelos';

export type TipoFormulario = 'entrada' | 'saida' | 'transferencia' | 'ajuste';

export interface ValoresFormulario {
  tipo: TipoFormulario;
  produtoId: string;
  depositoId: string;
  depositoDestinoId: string;
  quantidade: number | null;
  motivo: string;
}

/**
 * Regras de preenchimento por tipo, espelhando os validadores da API.
 * Retorna um mapa campo → mensagem; vazio significa formulário válido.
 */
export function validarMovimentacao(v: ValoresFormulario): Record<string, string> {
  const erros: Record<string, string> = {};
  if (!v.produtoId) erros['produtoId'] = 'Selecione o produto.';
  if (!v.depositoId) erros['depositoId'] = v.tipo === 'transferencia' ? 'Selecione a origem.' : 'Selecione o depósito.';

  if (v.tipo === 'transferencia') {
    if (!v.depositoDestinoId) erros['depositoDestinoId'] = 'Selecione o destino.';
    else if (v.depositoDestinoId === v.depositoId) erros['depositoDestinoId'] = 'Origem e destino devem ser diferentes.';
  }

  const quantidade = v.quantidade;
  if (quantidade === null || Number.isNaN(quantidade)) {
    erros['quantidade'] = v.tipo === 'ajuste' ? 'Informe a quantidade contada.' : 'Informe a quantidade.';
  } else if (v.tipo === 'ajuste' ? quantidade < 0 : quantidade <= 0) {
    erros['quantidade'] = v.tipo === 'ajuste' ? 'A contagem não pode ser negativa.' : 'A quantidade deve ser maior que zero.';
  } else if (Math.round(quantidade * 1000) !== quantidade * 1000) {
    erros['quantidade'] = 'Use no máximo 3 casas decimais.';
  }

  if (v.tipo === 'ajuste' && !v.motivo.trim()) erros['motivo'] = 'O ajuste de inventário exige motivo.';
  if (v.motivo.length > 500) erros['motivo'] = 'Máximo de 500 caracteres.';
  return erros;
}

/** Monta o corpo exato que cada endpoint de movimentação espera. */
export function montarMovimentacao(v: ValoresFormulario): NovaMovimentacao {
  const quantidade = v.quantidade ?? 0;
  const motivo = v.motivo.trim();
  switch (v.tipo) {
    case 'entrada':
      return { tipo: 'entrada', corpo: { produtoId: v.produtoId, depositoId: v.depositoId, quantidade, fornecedorId: null } };
    case 'saida':
      return { tipo: 'saida', corpo: { produtoId: v.produtoId, depositoId: v.depositoId, quantidade, motivo: motivo || null } };
    case 'transferencia':
      return {
        tipo: 'transferencia',
        corpo: { produtoId: v.produtoId, depositoOrigemId: v.depositoId, depositoDestinoId: v.depositoDestinoId, quantidade },
      };
    case 'ajuste':
      return { tipo: 'ajuste', corpo: { produtoId: v.produtoId, depositoId: v.depositoId, quantidadeContada: quantidade, motivo } };
  }
}

/** Chave nova por operação; reaproveitada em reenvios da mesma operação. */
export function novaChaveIdempotencia(): string {
  return globalThis.crypto?.randomUUID?.() ?? `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}
