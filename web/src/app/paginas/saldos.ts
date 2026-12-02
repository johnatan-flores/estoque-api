import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { CatalogoService } from '../core/catalogo.service';
import { EstoqueApi } from '../core/estoque-api.service';
import { lerProblema } from '../core/http';
import { AlertaEstoque, Saldo } from '../core/modelos';

@Component({
  selector: 'app-saldos',
  imports: [DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cabecalho-pagina">
      <div>
        <h1>Saldos</h1>
        <p>Físico, reservado e disponível por produto e depósito.</p>
      </div>
      <button type="button" class="botao" (click)="carregar()" [disabled]="carregando()">
        {{ carregando() ? 'Atualizando…' : 'Atualizar' }}
      </button>
    </div>

    @if (erro()) {
      <div class="erro-bloco" role="alert">{{ erro() }}</div>
    }

    <section class="indicadores" aria-label="Resumo">
      <div class="cartao indicador">
        <span class="rotulo">Produtos ativos</span>
        <strong>{{ catalogo.produtosAtivos().length }}</strong>
      </div>
      <div class="cartao indicador">
        <span class="rotulo">Posições com saldo</span>
        <strong>{{ posicoesComSaldo() }}</strong>
        <span class="suave">em {{ catalogo.depositosAtivos().length }} depósito(s)</span>
      </div>
      <div class="cartao indicador">
        <span class="rotulo">Com reserva</span>
        <strong>{{ posicoesComReserva() }}</strong>
        <span class="suave">posições aguardando baixa</span>
      </div>
      <div class="cartao indicador" [class.critico]="alertas().length > 0">
        <span class="rotulo">Abaixo do mínimo</span>
        <strong>{{ alertas().length }}</strong>
        <span class="suave">produto(s)</span>
      </div>
    </section>

    @if (alertas().length > 0) {
      <section class="cartao alertas" aria-labelledby="titulo-alertas">
        <h2 id="titulo-alertas">Reposição necessária</h2>
        <ul>
          @for (alerta of alertas(); track alerta.produtoId) {
            <li>
              <div class="linha-alerta">
                <span><span class="sku">{{ alerta.sku }}</span> · {{ alerta.produto }}</span>
                <span class="num">{{ alerta.quantidadeDisponivel | number: '1.0-3' }} de {{ alerta.estoqueMinimo | number: '1.0-3' }}</span>
              </div>
              <div class="barra" role="progressbar" [attr.aria-valuenow]="percentual(alerta)" aria-valuemin="0" aria-valuemax="100"
                   [attr.aria-label]="'Cobertura do estoque mínimo de ' + alerta.sku">
                <span [style.width.%]="percentual(alerta)"></span>
              </div>
            </li>
          }
        </ul>
        @if (auth.podeMovimentar()) {
          <a routerLink="/movimentar" [queryParams]="{ tipo: 'entrada' }" class="botao pequeno">Registrar entrada</a>
        }
      </section>
    }

    <div class="barra-filtros">
      <div class="campo">
        <label for="busca">Buscar</label>
        <input id="busca" type="search" placeholder="SKU ou nome" [value]="busca()" (input)="busca.set($any($event.target).value)" />
      </div>
      <div class="campo">
        <label for="deposito">Depósito</label>
        <select id="deposito" [value]="depositoId()" (change)="depositoId.set($any($event.target).value)">
          <option value="">Todos</option>
          @for (deposito of catalogo.depositos(); track deposito.id) {
            <option [value]="deposito.id" [selected]="deposito.id === depositoId()">{{ deposito.nome }}</option>
          }
        </select>
      </div>
    </div>

    <div class="tabela-wrapper">
      <table class="tabela">
        <caption class="visualmente-oculto">Saldos por produto e depósito</caption>
        <thead>
          <tr>
            <th scope="col">SKU</th>
            <th scope="col">Produto</th>
            <th scope="col">Depósito</th>
            <th scope="col" class="num">Físico</th>
            <th scope="col" class="num">Reservado</th>
            <th scope="col" class="num">Disponível</th>
          </tr>
        </thead>
        <tbody>
          @for (saldo of saldosFiltrados(); track saldo.produtoId + saldo.depositoId) {
            <tr>
              <td class="sku">{{ saldo.sku }}</td>
              <td class="quebra">{{ saldo.produto }}</td>
              <td>{{ saldo.deposito }}</td>
              <td class="num">{{ saldo.quantidadeFisica | number: '1.0-3' }}</td>
              <td class="num">
                @if (saldo.quantidadeReservada > 0) {
                  <span class="selo alerta">{{ saldo.quantidadeReservada | number: '1.0-3' }}</span>
                } @else {
                  <span class="suave">0</span>
                }
              </td>
              <td class="num"><strong>{{ saldo.quantidadeDisponivel | number: '1.0-3' }}</strong></td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="vazio">{{ carregando() ? 'Carregando…' : 'Nenhum saldo encontrado.' }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .indicadores { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 12px; margin-bottom: 16px; }
    .indicador { display: grid; gap: 2px; }
    .indicador .rotulo { font-size: 0.8rem; font-weight: 600; color: var(--texto-suave); }
    .indicador strong { font-size: 1.75rem; font-weight: 700; font-variant-numeric: tabular-nums; }
    .indicador .suave { font-size: 0.8rem; }
    .indicador.critico { border-color: var(--perigo); background: var(--perigo-fundo); }
    .indicador.critico strong { color: var(--perigo); }
    .alertas { margin-bottom: 16px; display: grid; gap: 12px; justify-items: start; }
    .alertas ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 12px; width: 100%; }
    .linha-alerta { display: flex; justify-content: space-between; gap: 12px; font-size: 0.875rem; margin-bottom: 4px; }
    .linha-alerta .num { font-variant-numeric: tabular-nums; color: var(--texto-suave); white-space: nowrap; }
    .barra { height: 6px; border-radius: 999px; background: var(--superficie-2); overflow: hidden; }
    .barra span { display: block; height: 100%; background: var(--perigo); border-radius: inherit; }
  `,
})
export class SaldosPage {
  private readonly api = inject(EstoqueApi);
  protected readonly catalogo = inject(CatalogoService);
  protected readonly auth = inject(AuthService);

  protected readonly saldos = signal<Saldo[]>([]);
  protected readonly alertas = signal<AlertaEstoque[]>([]);
  protected readonly carregando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly busca = signal('');
  protected readonly depositoId = signal('');

  protected readonly saldosFiltrados = computed(() => {
    const termo = this.busca().trim().toLowerCase();
    const deposito = this.depositoId();
    return this.saldos().filter((s) =>
      (!deposito || s.depositoId === deposito) &&
      (!termo || s.sku.toLowerCase().includes(termo) || s.produto.toLowerCase().includes(termo)));
  });
  protected readonly posicoesComSaldo = computed(() => this.saldos().filter((s) => s.quantidadeFisica > 0).length);
  protected readonly posicoesComReserva = computed(() => this.saldos().filter((s) => s.quantidadeReservada > 0).length);

  constructor() {
    this.carregar();
  }

  carregar(): void {
    this.carregando.set(true);
    this.erro.set(null);
    forkJoin({ saldos: this.api.saldos(), alertas: this.api.abaixoDoMinimo() }).subscribe({
      next: ({ saldos, alertas }) => {
        this.saldos.set(saldos);
        this.alertas.set(alertas);
        this.carregando.set(false);
      },
      error: (e) => {
        this.erro.set(lerProblema(e).mensagem);
        this.carregando.set(false);
      },
    });
  }

  protected percentual(alerta: AlertaEstoque): number {
    if (alerta.estoqueMinimo <= 0) return 100;
    return Math.max(0, Math.min(100, Math.round((alerta.quantidadeDisponivel / alerta.estoqueMinimo) * 100)));
  }
}
