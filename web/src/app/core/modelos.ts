// Contratos espelhando os DTOs da Estoque API (JSON camelCase, enums como string).

export type Perfil = 'Admin' | 'Operador' | 'Leitor';

export type TipoMovimentacao = 'Entrada' | 'Saida' | 'Transferencia' | 'Ajuste' | 'BaixaReserva' | 'Estorno';

export interface Pagina<T> {
  itens: T[];
  numeroPagina: number;
  tamanhoPagina: number;
  total: number;
}

export interface Produto {
  id: string;
  sku: string;
  nome: string;
  unidade: string;
  estoqueMinimo: number;
  categoriaId: string | null;
  ativo: boolean;
}

export interface CriarProduto {
  sku: string;
  nome: string;
  unidade: string;
  estoqueMinimo: number;
  categoriaId: string | null;
}

export interface Deposito {
  id: string;
  nome: string;
  ativo: boolean;
}

export interface Saldo {
  produtoId: string;
  sku: string;
  produto: string;
  depositoId: string;
  deposito: string;
  quantidadeFisica: number;
  quantidadeReservada: number;
  quantidadeDisponivel: number;
}

export interface AlertaEstoque {
  produtoId: string;
  sku: string;
  produto: string;
  estoqueMinimo: number;
  quantidadeDisponivel: number;
}

export interface Movimentacao {
  id: string;
  tipo: TipoMovimentacao;
  produtoId: string;
  depositoOrigemId: string | null;
  depositoDestinoId: string | null;
  quantidade: number;
  motivo: string | null;
  usuario: string;
  criadoEm: string;
  fornecedorId: string | null;
  reservaId: string | null;
  movimentacaoEstornadaId: string | null;
}

export interface FiltroExtrato {
  produtoId?: string | null;
  depositoId?: string | null;
  tipo?: TipoMovimentacao | null;
  de?: string | null;
  ate?: string | null;
  pagina: number;
  tamanho: number;
}

/** Requisições de movimentação, uma por tipo (o formulário escolhe qual montar). */
export type NovaMovimentacao =
  | { tipo: 'entrada'; corpo: { produtoId: string; depositoId: string; quantidade: number; fornecedorId: string | null } }
  | { tipo: 'saida'; corpo: { produtoId: string; depositoId: string; quantidade: number; motivo: string | null } }
  | { tipo: 'transferencia'; corpo: { produtoId: string; depositoOrigemId: string; depositoDestinoId: string; quantidade: number } }
  | { tipo: 'ajuste'; corpo: { produtoId: string; depositoId: string; quantidadeContada: number; motivo: string } };

export const ROTULO_TIPO: Record<TipoMovimentacao, string> = {
  Entrada: 'Entrada',
  Saida: 'Saída',
  Transferencia: 'Transferência',
  Ajuste: 'Ajuste',
  BaixaReserva: 'Baixa de reserva',
  Estorno: 'Estorno',
};
