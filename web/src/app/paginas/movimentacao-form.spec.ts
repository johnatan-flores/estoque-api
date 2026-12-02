import { describe, expect, it } from 'vitest';
import { ValoresFormulario, montarMovimentacao, novaChaveIdempotencia, validarMovimentacao } from './movimentacao-form';
import { intervaloDoFiltro } from './extrato';

const base: ValoresFormulario = {
  tipo: 'saida', produtoId: 'p1', depositoId: 'd1', depositoDestinoId: '', quantidade: 2, motivo: '',
};

describe('validarMovimentacao', () => {
  it('aceita uma saída completa', () => {
    expect(validarMovimentacao(base)).toEqual({});
  });

  it('exige produto, depósito e quantidade', () => {
    const erros = validarMovimentacao({ ...base, produtoId: '', depositoId: '', quantidade: null });
    expect(Object.keys(erros).sort()).toEqual(['depositoId', 'produtoId', 'quantidade']);
  });

  it('recusa quantidade zero fora do ajuste', () => {
    expect(validarMovimentacao({ ...base, quantidade: 0 })['quantidade']).toBeDefined();
  });

  it('recusa transferência para o mesmo depósito', () => {
    const erros = validarMovimentacao({ ...base, tipo: 'transferencia', depositoDestinoId: 'd1' });
    expect(erros['depositoDestinoId']).toContain('diferentes');
  });

  it('ajuste aceita contagem zero, mas exige motivo', () => {
    const erros = validarMovimentacao({ ...base, tipo: 'ajuste', quantidade: 0, motivo: '  ' });
    expect(erros['quantidade']).toBeUndefined();
    expect(erros['motivo']).toBeDefined();
  });

  it('limita a 3 casas decimais, como o banco', () => {
    expect(validarMovimentacao({ ...base, quantidade: 1.2345 })['quantidade']).toContain('3 casas');
    expect(validarMovimentacao({ ...base, quantidade: 1.234 })).toEqual({});
  });
});

describe('montarMovimentacao', () => {
  it('ajuste envia quantidadeContada para o endpoint de ajuste', () => {
    const mov = montarMovimentacao({ ...base, tipo: 'ajuste', quantidade: 7, motivo: ' Inventário ' });
    expect(mov).toEqual({ tipo: 'ajuste', corpo: { produtoId: 'p1', depositoId: 'd1', quantidadeContada: 7, motivo: 'Inventário' } });
  });

  it('transferência usa origem e destino', () => {
    const mov = montarMovimentacao({ ...base, tipo: 'transferencia', depositoDestinoId: 'd2' });
    expect(mov.corpo).toEqual({ produtoId: 'p1', depositoOrigemId: 'd1', depositoDestinoId: 'd2', quantidade: 2 });
  });

  it('saída sem motivo envia null', () => {
    expect(montarMovimentacao(base).corpo).toMatchObject({ motivo: null });
  });
});

describe('novaChaveIdempotencia', () => {
  it('gera chaves diferentes a cada operação', () => {
    expect(novaChaveIdempotencia()).not.toBe(novaChaveIdempotencia());
  });
});

describe('intervaloDoFiltro', () => {
  it('inclui o dia inteiro em "até"', () => {
    const { de, ate } = intervaloDoFiltro('2026-12-01', '2026-12-01');
    expect(new Date(ate!).getTime() - new Date(de!).getTime()).toBe(24 * 60 * 60 * 1000);
  });

  it('ignora datas vazias', () => {
    expect(intervaloDoFiltro('', '')).toEqual({ de: null, ate: null });
  });
});
