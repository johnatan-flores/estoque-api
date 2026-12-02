import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import {
  AlertaEstoque, CriarProduto, Deposito, FiltroExtrato, Movimentacao, NovaMovimentacao, Pagina, Produto, Saldo,
} from './modelos';

export interface ResultadoMovimentacao {
  movimentacao: Movimentacao;
  repetida: boolean;
}

/** Cliente tipado da Estoque API. Caminhos relativos: em dev o proxy do Angular, no Docker o nginx. */
@Injectable({ providedIn: 'root' })
export class EstoqueApi {
  private readonly http = inject(HttpClient);

  produtos(busca: string | null, ativo: boolean | null, pagina: number, tamanho: number): Observable<Pagina<Produto>> {
    return this.http.get<Pagina<Produto>>('/api/produtos', { params: parametros({ busca, ativo, pagina, tamanho }) });
  }

  criarProduto(produto: CriarProduto): Observable<Produto> {
    return this.http.post<Produto>('/api/produtos', produto);
  }

  inativarProduto(id: string): Observable<void> {
    return this.http.post<void>(`/api/produtos/${id}/inativar`, null);
  }

  depositos(): Observable<Deposito[]> {
    return this.http.get<Deposito[]>('/api/depositos');
  }

  saldos(produtoId?: string | null, depositoId?: string | null): Observable<Saldo[]> {
    return this.http.get<Saldo[]>('/api/saldos', { params: parametros({ produtoId, depositoId }) });
  }

  abaixoDoMinimo(): Observable<AlertaEstoque[]> {
    return this.http.get<AlertaEstoque[]>('/api/saldos/abaixo-do-minimo');
  }

  extrato(filtro: FiltroExtrato): Observable<Pagina<Movimentacao>> {
    return this.http.get<Pagina<Movimentacao>>('/api/movimentacoes', { params: parametros({ ...filtro }) });
  }

  /**
   * A chave de idempotência é gerada uma vez por formulário e reaproveitada se o usuário reenviar
   * (duplo clique, timeout). Assim a mesma operação nunca é lançada duas vezes.
   */
  movimentar(movimentacao: NovaMovimentacao, chaveIdempotencia: string): Observable<ResultadoMovimentacao> {
    return this.http
      .post<Movimentacao>(`/api/movimentacoes/${movimentacao.tipo}`, movimentacao.corpo, {
        headers: new HttpHeaders({ 'Idempotency-Key': chaveIdempotencia }),
        observe: 'response',
      })
      .pipe(map((resposta) => ({
        movimentacao: resposta.body!,
        // 200 + cabeçalho = a API reconheceu um reenvio e devolveu a movimentação já registrada.
        repetida: resposta.headers.get('Idempotency-Replayed') === 'true',
      })));
  }

  estornar(id: string, motivo: string, chaveIdempotencia: string): Observable<Movimentacao> {
    return this.http.post<Movimentacao>(`/api/movimentacoes/${id}/estorno`, { motivo }, {
      headers: new HttpHeaders({ 'Idempotency-Key': chaveIdempotencia }),
    });
  }
}

/** Monta query string ignorando valores vazios. */
export function parametros(valores: Record<string, string | number | boolean | null | undefined>): HttpParams {
  let params = new HttpParams();
  for (const [chave, valor] of Object.entries(valores)) {
    if (valor !== null && valor !== undefined && valor !== '') params = params.set(chave, String(valor));
  }
  return params;
}
