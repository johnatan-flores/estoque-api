import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { AuthService } from '../core/auth.service';
import { AvisosService } from '../core/avisos.service';
import { CatalogoService } from '../core/catalogo.service';
import { EstoqueApi } from '../core/estoque-api.service';
import { lerProblema } from '../core/http';
import { FiltroExtrato, Movimentacao, Pagina, ROTULO_TIPO, TipoMovimentacao } from '../core/modelos';
import { novaChaveIdempotencia } from './movimentacao-form';

const TAMANHO_PAGINA = 25;

/** Converte as datas do filtro (dia local) em instantes ISO; "até" inclui o dia inteiro. */
export function intervaloDoFiltro(de: string, ate: string): { de: string | null; ate: string | null } {
  const inicio = de ? new Date(`${de}T00:00:00`) : null;
  const fim = ate ? new Date(`${ate}T00:00:00`) : null;
  if (fim) fim.setDate(fim.getDate() + 1);
  return { de: inicio?.toISOString() ?? null, ate: fim?.toISOString() ?? null };
}

@Component({
  selector: 'app-extrato',
  imports: [DatePipe, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cabecalho-pagina">
      <div>
        <h1>Extrato</h1>
        <p>Movimentações imutáveis, da mais recente para a mais antiga. Correções são feitas por estorno.</p>
      </div>
    </div>

    <form class="barra-filtros" (submit)="$event.preventDefault(); buscar(1)">
      <div class="campo">
        <label for="f-produto">Produto</label>
        <select id="f-produto" [value]="filtroProduto()" (change)="filtroProduto.set($any($event.target).value)">
          <option value="">Todos</option>
          @for (produto of catalogo.produtos(); track produto.id) {
            <option [value]="produto.id" [selected]="produto.id === filtroProduto()">{{ produto.sku }}</option>
          }
        </select>
      </div>
      <div class="campo">
        <label for="f-deposito">Depósito</label>
        <select id="f-deposito" [value]="filtroDeposito()" (change)="filtroDeposito.set($any($event.target).value)">
          <option value="">Todos</option>
          @for (deposito of catalogo.depositos(); track deposito.id) {
            <option [value]="deposito.id" [selected]="deposito.id === filtroDeposito()">{{ deposito.nome }}</option>
          }
        </select>
      </div>
      <div class="campo">
        <label for="f-tipo">Tipo</label>
        <select id="f-tipo" [value]="filtroTipo()" (change)="filtroTipo.set($any($event.target).value)">
          <option value="">Todos</option>
          @for (tipo of tipos; track tipo) {
            <option [value]="tipo" [selected]="tipo === filtroTipo()">{{ rotulos[tipo] }}</option>
          }
        </select>
      </div>
      <div class="campo">
        <label for="f-de">De</label>
        <input id="f-de" type="date" [value]="filtroDe()" (change)="filtroDe.set($any($event.target).value)" />
      </div>
      <div class="campo">
        <label for="f-ate">Até</label>
        <input id="f-ate" type="date" [value]="filtroAte()" (change)="filtroAte.set($any($event.target).value)" />
      </div>
      <button type="submit" class="botao primario">Filtrar</button>
      <button type="button" class="botao" (click)="limpar()">Limpar</button>
    </form>

    @if (erro()) {
      <div class="erro-bloco" role="alert">{{ erro() }}</div>
    }

    <div class="tabela-wrapper">
      <table class="tabela">
        <caption class="visualmente-oculto">Extrato de movimentações</caption>
        <thead>
          <tr>
            <th scope="col">Data</th>
            <th scope="col">Tipo</th>
            <th scope="col">SKU</th>
            <th scope="col">Origem</th>
            <th scope="col">Destino</th>
            <th scope="col" class="num">Quantidade</th>
            <th scope="col">Motivo</th>
            <th scope="col">Usuário</th>
            @if (auth.podeMovimentar()) { <th scope="col"><span class="visualmente-oculto">Ações</span></th> }
          </tr>
        </thead>
        <tbody>
          @for (mov of pagina()?.itens ?? []; track mov.id) {
            <tr [class.estornada]="estornadas().has(mov.id)">
              <td>{{ mov.criadoEm | date: 'dd/MM/yyyy HH:mm' }}</td>
              <td><span class="selo" [class]="'selo ' + classeTipo(mov.tipo)">{{ rotulos[mov.tipo] }}</span></td>
              <td class="sku">{{ catalogo.produto(mov.produtoId)?.sku ?? '—' }}</td>
              <td>{{ catalogo.nomeDeposito(mov.depositoOrigemId) }}</td>
              <td>{{ catalogo.nomeDeposito(mov.depositoDestinoId) }}</td>
              <td class="num">{{ mov.quantidade | number: '1.0-3' }}</td>
              <td class="quebra suave">{{ mov.motivo ?? '' }}</td>
              <td>{{ mov.usuario }}</td>
              @if (auth.podeMovimentar()) {
                <td class="num">
                  @if (mov.tipo !== 'Estorno' && !estornadas().has(mov.id)) {
                    <button type="button" class="botao pequeno" (click)="abrirEstorno(mov)">Estornar</button>
                  } @else if (estornadas().has(mov.id)) {
                    <span class="suave">Estornada</span>
                  }
                </td>
              }
            </tr>
          } @empty {
            <tr><td [attr.colspan]="auth.podeMovimentar() ? 9 : 8" class="vazio">{{ carregando() ? 'Carregando…' : 'Nenhuma movimentação para estes filtros.' }}</td></tr>
          }
        </tbody>
      </table>
    </div>

    @if (pagina(); as p) {
      <div class="paginacao">
        <span>{{ p.total }} movimentação(ões) · página {{ p.numeroPagina }} de {{ totalPaginas() }}</span>
        <div class="acoes">
          <button type="button" class="botao pequeno" [disabled]="p.numeroPagina <= 1" (click)="buscar(p.numeroPagina - 1)">Anterior</button>
          <button type="button" class="botao pequeno" [disabled]="p.numeroPagina >= totalPaginas()" (click)="buscar(p.numeroPagina + 1)">Próxima</button>
        </div>
      </div>
    }

    <dialog #dialogo aria-labelledby="titulo-estorno">
      <form (submit)="$event.preventDefault(); confirmarEstorno()">
        <h2 id="titulo-estorno">Estornar movimentação</h2>
        @if (emEstorno(); as mov) {
          <p class="resumo">
            {{ rotulos[mov.tipo] }} de <strong>{{ mov.quantidade | number: '1.0-3' }}</strong>
            {{ catalogo.produto(mov.produtoId)?.sku }} em {{ mov.criadoEm | date: 'dd/MM/yyyy HH:mm' }}.
            O estorno lança o movimento inverso; a original permanece no extrato.
          </p>
        }
        @if (erroEstorno()) {
          <div class="erro-bloco" role="alert">{{ erroEstorno() }}</div>
        }
        <div class="campo">
          <label for="motivo-estorno">Motivo</label>
          <textarea id="motivo-estorno" maxlength="500" required [value]="motivoEstorno()" (input)="motivoEstorno.set($any($event.target).value)"
                    placeholder="Ex.: lançado no depósito errado"></textarea>
        </div>
        <div class="acoes-dialogo">
          <button type="button" class="botao" (click)="dialogo.close()">Cancelar</button>
          <button type="submit" class="botao primario" [disabled]="!motivoEstorno().trim() || estornando()">
            {{ estornando() ? 'Estornando…' : 'Confirmar estorno' }}
          </button>
        </div>
      </form>
    </dialog>
  `,
  styles: `
    .barra-filtros .campo { flex: 1 1 140px; min-width: 140px; }
    tr.estornada td { color: var(--texto-suave); }
    tr.estornada td:not(:last-child) { text-decoration: line-through; text-decoration-color: var(--borda); }
    .resumo { margin: 0; font-size: 0.9rem; color: var(--texto-suave); }
  `,
})
export class ExtratoPage {
  private readonly api = inject(EstoqueApi);
  private readonly avisos = inject(AvisosService);
  protected readonly catalogo = inject(CatalogoService);
  protected readonly auth = inject(AuthService);
  private readonly dialogo = viewChild.required<ElementRef<HTMLDialogElement>>('dialogo');

  readonly produtoId = input<string>();

  protected readonly rotulos = ROTULO_TIPO;
  protected readonly tipos = Object.keys(ROTULO_TIPO) as TipoMovimentacao[];

  protected readonly filtroProduto = signal('');
  protected readonly filtroDeposito = signal('');
  protected readonly filtroTipo = signal('');
  protected readonly filtroDe = signal('');
  protected readonly filtroAte = signal('');

  protected readonly pagina = signal<Pagina<Movimentacao> | null>(null);
  protected readonly carregando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected readonly emEstorno = signal<Movimentacao | null>(null);
  protected readonly motivoEstorno = signal('');
  protected readonly estornando = signal(false);
  protected readonly erroEstorno = signal<string | null>(null);
  private chaveEstorno = '';

  /** IDs estornados visíveis nesta página (o estorno aponta para a original). */
  protected readonly estornadas = computed(() =>
    new Set((this.pagina()?.itens ?? []).map((m) => m.movimentacaoEstornadaId).filter((id): id is string => !!id)));

  constructor() {
    effect(() => {
      const produtoId = this.produtoId();
      untracked(() => {
        this.filtroProduto.set(produtoId ?? '');
        this.buscar(1);
      });
    });
  }

  protected totalPaginas(): number {
    const p = this.pagina();
    return p ? Math.max(1, Math.ceil(p.total / p.tamanhoPagina)) : 1;
  }

  protected limpar(): void {
    this.filtroProduto.set('');
    this.filtroDeposito.set('');
    this.filtroTipo.set('');
    this.filtroDe.set('');
    this.filtroAte.set('');
    this.buscar(1);
  }

  protected buscar(numero: number): void {
    const intervalo = intervaloDoFiltro(this.filtroDe(), this.filtroAte());
    const filtro: FiltroExtrato = {
      produtoId: this.filtroProduto() || null,
      depositoId: this.filtroDeposito() || null,
      tipo: (this.filtroTipo() || null) as TipoMovimentacao | null,
      de: intervalo.de,
      ate: intervalo.ate,
      pagina: numero,
      tamanho: TAMANHO_PAGINA,
    };
    this.carregando.set(true);
    this.erro.set(null);
    this.api.extrato(filtro).subscribe({
      next: (pagina) => {
        this.pagina.set(pagina);
        this.carregando.set(false);
      },
      error: (e) => {
        this.erro.set(lerProblema(e).mensagem);
        this.carregando.set(false);
      },
    });
  }

  protected classeTipo(tipo: TipoMovimentacao): string {
    switch (tipo) {
      case 'Entrada': return 'sucesso';
      case 'Saida':
      case 'BaixaReserva': return 'perigo';
      case 'Estorno':
      case 'Ajuste': return 'alerta';
      default: return 'destaque';
    }
  }

  protected abrirEstorno(mov: Movimentacao): void {
    this.emEstorno.set(mov);
    this.motivoEstorno.set('');
    this.erroEstorno.set(null);
    this.chaveEstorno = novaChaveIdempotencia();
    this.dialogo().nativeElement.showModal();
  }

  protected confirmarEstorno(): void {
    const mov = this.emEstorno();
    if (!mov || !this.motivoEstorno().trim() || this.estornando()) return;
    this.estornando.set(true);
    this.erroEstorno.set(null);
    this.api.estornar(mov.id, this.motivoEstorno().trim(), this.chaveEstorno).subscribe({
      next: () => {
        this.estornando.set(false);
        this.dialogo().nativeElement.close();
        this.avisos.sucesso('Movimentação estornada.');
        this.buscar(1);
      },
      error: (e) => {
        this.estornando.set(false);
        this.erroEstorno.set(lerProblema(e).mensagem);
      },
    });
  }
}
