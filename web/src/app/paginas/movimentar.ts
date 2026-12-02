import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { AvisosService } from '../core/avisos.service';
import { CatalogoService } from '../core/catalogo.service';
import { EstoqueApi } from '../core/estoque-api.service';
import { Problema, lerProblema } from '../core/http';
import { Movimentacao, ROTULO_TIPO, Saldo } from '../core/modelos';
import { TipoFormulario, ValoresFormulario, montarMovimentacao, novaChaveIdempotencia, validarMovimentacao } from './movimentacao-form';

const TIPOS: { valor: TipoFormulario; rotulo: string; descricao: string; somenteAdmin?: boolean }[] = [
  { valor: 'entrada', rotulo: 'Entrada', descricao: 'Mercadoria recebida: soma ao saldo físico.' },
  { valor: 'saida', rotulo: 'Saída', descricao: 'Venda ou consumo: só sai o que estiver disponível (físico − reservado).' },
  { valor: 'transferencia', rotulo: 'Transferência', descricao: 'Move entre depósitos de uma vez: sai da origem e entra no destino.' },
  { valor: 'ajuste', rotulo: 'Ajuste', descricao: 'Inventário: informe a quantidade contada; a diferença vira movimentação.', somenteAdmin: true },
];

@Component({
  selector: 'app-movimentar',
  imports: [DecimalPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cabecalho-pagina">
      <div>
        <h1>Nova movimentação</h1>
        <p>{{ descricaoTipo() }}</p>
      </div>
    </div>

    <div class="grade">
      <form class="cartao formulario" (submit)="$event.preventDefault(); enviar()" novalidate>
        <fieldset class="tipos">
          <legend class="visualmente-oculto">Tipo de movimentação</legend>
          @for (opcao of tiposDisponiveis(); track opcao.valor) {
            <label class="tipo" [class.selecionado]="valores().tipo === opcao.valor">
              <input type="radio" name="tipo" [value]="opcao.valor" [checked]="valores().tipo === opcao.valor" (change)="mudarTipo(opcao.valor)" />
              {{ opcao.rotulo }}
            </label>
          }
        </fieldset>

        @if (problema(); as p) {
          <div class="erro-bloco" role="alert">{{ p.mensagem }}</div>
        }

        <div class="campo">
          <label for="produto">Produto</label>
          <select id="produto" [value]="valores().produtoId" (change)="definir('produtoId', $any($event.target).value)" [class.invalido]="erro('produtoId')">
            <option value="">Selecione…</option>
            @for (produto of catalogo.produtosAtivos(); track produto.id) {
              <option [value]="produto.id" [selected]="produto.id === valores().produtoId">{{ produto.sku }} · {{ produto.nome }}</option>
            }
          </select>
          @if (erro('produtoId'); as msg) { <span class="erro-campo">{{ msg }}</span> }
        </div>

        <div class="linha">
          <div class="campo">
            <label for="deposito">{{ valores().tipo === 'transferencia' ? 'Origem' : 'Depósito' }}</label>
            <select id="deposito" [value]="valores().depositoId" (change)="definir('depositoId', $any($event.target).value)" [class.invalido]="erro('depositoId')">
              <option value="">Selecione…</option>
              @for (deposito of catalogo.depositosAtivos(); track deposito.id) {
                <option [value]="deposito.id" [selected]="deposito.id === valores().depositoId">{{ deposito.nome }}</option>
              }
            </select>
            @if (erro('depositoId'); as msg) { <span class="erro-campo">{{ msg }}</span> }
          </div>

          @if (valores().tipo === 'transferencia') {
            <div class="campo">
              <label for="destino">Destino</label>
              <select id="destino" [value]="valores().depositoDestinoId" (change)="definir('depositoDestinoId', $any($event.target).value)" [class.invalido]="erro('depositoDestinoId')">
                <option value="">Selecione…</option>
                @for (deposito of catalogo.depositosAtivos(); track deposito.id) {
                  <option [value]="deposito.id" [disabled]="deposito.id === valores().depositoId" [selected]="deposito.id === valores().depositoDestinoId">{{ deposito.nome }}</option>
                }
              </select>
              @if (erro('depositoDestinoId'); as msg) { <span class="erro-campo">{{ msg }}</span> }
            </div>
          }
        </div>

        <div class="campo">
          <label for="quantidade">
            {{ valores().tipo === 'ajuste' ? 'Quantidade contada' : 'Quantidade' }}
            @if (unidade()) { <span class="suave">({{ unidade() }})</span> }
          </label>
          <input id="quantidade" type="number" inputmode="decimal" step="0.001" [min]="valores().tipo === 'ajuste' ? 0 : 0.001"
                 [value]="valores().quantidade ?? ''" (input)="definirQuantidade($any($event.target).value)" [class.invalido]="erro('quantidade')" />
          @if (erro('quantidade'); as msg) {
            <span class="erro-campo">{{ msg }}</span>
          } @else if (previa(); as texto) {
            <span class="ajuda" [class.aviso]="previaEmRisco()">{{ texto }}</span>
          }
        </div>

        @if (valores().tipo === 'saida' || valores().tipo === 'ajuste') {
          <div class="campo">
            <label for="motivo">Motivo {{ valores().tipo === 'ajuste' ? '' : '(opcional)' }}</label>
            <textarea id="motivo" maxlength="500" [value]="valores().motivo" (input)="definir('motivo', $any($event.target).value)" [class.invalido]="erro('motivo')"
                      [placeholder]="valores().tipo === 'ajuste' ? 'Ex.: inventário mensal, avaria, quebra' : 'Ex.: venda balcão, consumo interno'"></textarea>
            @if (erro('motivo'); as msg) { <span class="erro-campo">{{ msg }}</span> }
          </div>
        }

        <div class="rodape">
          <span class="chave suave" title="Reenviar esta mesma operação (duplo clique, falha de rede) não gera lançamento duplicado.">
            Chave de idempotência: <code>{{ chave().slice(0, 8) }}…</code>
          </span>
          <button type="submit" class="botao primario" [disabled]="enviando()">
            {{ enviando() ? 'Registrando…' : 'Registrar ' + rotuloTipo().toLowerCase() }}
          </button>
        </div>
      </form>

      <aside class="lateral">
        <section class="cartao">
          <h2>Saldo do produto</h2>
          @if (!valores().produtoId) {
            <p class="suave">Selecione um produto para ver o saldo em cada depósito.</p>
          } @else if (saldos().length === 0) {
            <p class="suave">{{ carregandoSaldos() ? 'Carregando…' : 'Sem saldo em nenhum depósito.' }}</p>
          } @else {
            <table class="tabela compacta">
              <thead>
                <tr><th scope="col">Depósito</th><th scope="col" class="num">Físico</th><th scope="col" class="num">Disp.</th></tr>
              </thead>
              <tbody>
                @for (saldo of saldos(); track saldo.depositoId) {
                  <tr [class.foco]="saldo.depositoId === valores().depositoId || saldo.depositoId === valores().depositoDestinoId">
                    <td>{{ saldo.deposito }}</td>
                    <td class="num">{{ saldo.quantidadeFisica | number: '1.0-3' }}</td>
                    <td class="num"><strong>{{ saldo.quantidadeDisponivel | number: '1.0-3' }}</strong></td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </section>

        @if (ultima(); as u) {
          <section class="cartao ultima" aria-live="polite">
            <h2>Última registrada</h2>
            <p><span class="selo destaque">{{ rotulos[u.movimentacao.tipo] }}</span> {{ u.movimentacao.quantidade | number: '1.0-3' }} · {{ u.sku }}</p>
            @if (u.repetida) {
              <p class="suave">A API reconheceu um reenvio e devolveu a movimentação já existente. Nada foi lançado em dobro.</p>
            }
            <a routerLink="/extrato" [queryParams]="{ produtoId: u.movimentacao.produtoId }">Ver no extrato</a>
          </section>
        }
      </aside>
    </div>
  `,
  styles: `
    .grade { display: grid; grid-template-columns: minmax(0, 1fr) 320px; gap: 16px; align-items: start; }
    .formulario { display: grid; gap: 16px; padding: 20px; }
    .tipos { display: flex; flex-wrap: wrap; gap: 6px; border: 0; padding: 4px; margin: 0; background: var(--superficie-2); border-radius: 8px; }
    .tipo {
      position: relative; flex: 1 1 auto; text-align: center; padding: 8px 12px; border-radius: 6px; cursor: pointer;
      font-weight: 600; font-size: 0.9rem; color: var(--texto-suave);
    }
    .tipo input { position: absolute; inset: 0; width: 100%; height: 100%; min-height: 0; margin: 0; opacity: 0; cursor: pointer; }
    .tipo:has(input:focus-visible) { outline: 2px solid var(--destaque); }
    .tipo.selecionado { background: var(--superficie); color: var(--destaque); box-shadow: var(--sombra); }
    .linha { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 12px; }
    .ajuda.aviso { color: var(--alerta); font-weight: 600; }
    .rodape { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; justify-content: space-between; padding-top: 4px; }
    .chave { font-size: 0.78rem; }
    code { font-family: var(--fonte-mono); }
    .lateral { display: grid; gap: 16px; }
    .lateral h2 { margin-bottom: 10px; }
    .lateral p { margin: 0 0 8px; font-size: 0.875rem; }
    .compacta th, .compacta td { padding: 6px 4px; }
    .compacta th { background: none; }
    .compacta tr.foco td { background: var(--destaque-fundo); }
    .ultima a { font-size: 0.875rem; font-weight: 600; }

    @media (max-width: 860px) { .grade { grid-template-columns: 1fr; } }
  `,
})
export class MovimentarPage {
  private readonly api = inject(EstoqueApi);
  private readonly avisos = inject(AvisosService);
  protected readonly catalogo = inject(CatalogoService);
  private readonly auth = inject(AuthService);
  protected readonly rotulos = ROTULO_TIPO;

  /** Query params ?tipo=entrada&produtoId=... permitem chegar aqui já preenchido (ex.: alerta de reposição). */
  readonly tipo = input<string>();
  readonly produtoId = input<string>();

  protected readonly valores = signal<ValoresFormulario>({
    tipo: 'entrada', produtoId: '', depositoId: '', depositoDestinoId: '', quantidade: null, motivo: '',
  });
  protected readonly chave = signal(novaChaveIdempotencia());
  protected readonly tentouEnviar = signal(false);
  protected readonly enviando = signal(false);
  protected readonly problema = signal<Problema | null>(null);
  protected readonly saldos = signal<Saldo[]>([]);
  protected readonly carregandoSaldos = signal(false);
  protected readonly ultima = signal<{ movimentacao: Movimentacao; repetida: boolean; sku: string } | null>(null);

  protected readonly tiposDisponiveis = computed(() => TIPOS.filter((t) => !t.somenteAdmin || this.auth.ehAdmin()));
  protected readonly rotuloTipo = computed(() => TIPOS.find((t) => t.valor === this.valores().tipo)!.rotulo);
  protected readonly descricaoTipo = computed(() => TIPOS.find((t) => t.valor === this.valores().tipo)!.descricao);
  protected readonly unidade = computed(() => this.catalogo.produto(this.valores().produtoId)?.unidade ?? null);
  private readonly errosLocais = computed(() => validarMovimentacao(this.valores()));
  private readonly saldoSelecionado = computed(() => this.saldos().find((s) => s.depositoId === this.valores().depositoId));

  /** Mostra o efeito da operação antes de enviar. A regra continua sendo da API; aqui é só orientação. */
  protected readonly previa = computed(() => {
    const v = this.valores();
    if (!v.produtoId || !v.depositoId || v.quantidade === null) return null;
    const fisico = this.saldoSelecionado()?.quantidadeFisica ?? 0;
    const disponivel = this.saldoSelecionado()?.quantidadeDisponivel ?? 0;
    const fmt = (n: number) => n.toLocaleString('pt-BR', { maximumFractionDigits: 3 });
    switch (v.tipo) {
      case 'entrada': return `Saldo físico passa de ${fmt(fisico)} para ${fmt(fisico + v.quantidade)}.`;
      case 'saida':
      case 'transferencia':
        return v.quantidade > disponivel
          ? `Disponível na origem: ${fmt(disponivel)}. A API vai recusar esta quantidade.`
          : `Disponível na origem fica em ${fmt(disponivel - v.quantidade)}.`;
      case 'ajuste': {
        const diferenca = v.quantidade - fisico;
        if (diferenca === 0) return 'A contagem é igual ao saldo atual: não há o que ajustar.';
        return diferenca > 0 ? `Sobra de ${fmt(diferenca)} (entra no depósito).` : `Falta de ${fmt(-diferenca)} (sai do depósito).`;
      }
    }
  });
  protected readonly previaEmRisco = computed(() => {
    const v = this.valores();
    if (v.quantidade === null) return false;
    if (v.tipo === 'saida' || v.tipo === 'transferencia') return v.quantidade > (this.saldoSelecionado()?.quantidadeDisponivel ?? 0);
    return v.tipo === 'ajuste' && v.quantidade === (this.saldoSelecionado()?.quantidadeFisica ?? 0);
  });

  constructor() {
    // Aplica os query params uma vez, quando chegam.
    effect(() => {
      const tipo = this.tipo();
      const produtoId = this.produtoId();
      untracked(() => {
        if (tipo && this.tiposDisponiveis().some((t) => t.valor === tipo)) this.mudarTipo(tipo as TipoFormulario);
        if (produtoId) this.definir('produtoId', produtoId);
      });
    });

    // Recarrega o saldo sempre que o produto muda.
    effect(() => {
      const produtoId = this.valores().produtoId;
      untracked(() => this.carregarSaldos(produtoId));
    });
  }

  protected definir<K extends keyof ValoresFormulario>(campo: K, valor: ValoresFormulario[K]): void {
    this.valores.update((v) => ({ ...v, [campo]: valor }));
    this.problema.set(null);
  }

  protected definirQuantidade(texto: string): void {
    this.definir('quantidade', texto === '' ? null : Number(texto));
  }

  protected mudarTipo(tipo: TipoFormulario): void {
    this.valores.update((v) => ({ ...v, tipo, depositoDestinoId: '', motivo: '' }));
    this.tentouEnviar.set(false);
    this.problema.set(null);
  }

  /** Erro a mostrar no campo: validação local (após tentar enviar) ou erro de campo devolvido pela API. */
  protected erro(campo: string): string | null {
    const daApi = this.problema()?.campos[campo === 'quantidade' && this.valores().tipo === 'ajuste' ? 'quantidadeContada' : campo]?.[0];
    if (daApi) return daApi;
    return this.tentouEnviar() ? (this.errosLocais()[campo] ?? null) : null;
  }

  protected enviar(): void {
    this.tentouEnviar.set(true);
    if (Object.keys(this.errosLocais()).length > 0 || this.enviando()) return;

    const valores = this.valores();
    this.enviando.set(true);
    this.problema.set(null);
    this.api.movimentar(montarMovimentacao(valores), this.chave()).subscribe({
      next: ({ movimentacao, repetida }) => {
        const sku = this.catalogo.produto(movimentacao.produtoId)?.sku ?? '';
        this.ultima.set({ movimentacao, repetida, sku });
        this.avisos.sucesso(repetida ? 'Operação já registrada anteriormente.' : `${ROTULO_TIPO[movimentacao.tipo]} registrada.`);
        // Operação concluída: próxima operação ganha chave nova.
        this.chave.set(novaChaveIdempotencia());
        this.valores.update((v) => ({ ...v, quantidade: null, motivo: '' }));
        this.tentouEnviar.set(false);
        this.enviando.set(false);
        this.carregarSaldos(valores.produtoId);
      },
      error: (e) => {
        // Mantém a mesma chave: se a requisição chegou a ser gravada, o reenvio devolve a original.
        this.problema.set(lerProblema(e));
        this.enviando.set(false);
      },
    });
  }

  private carregarSaldos(produtoId: string): void {
    this.saldos.set([]);
    if (!produtoId) return;
    this.carregandoSaldos.set(true);
    this.api.saldos(produtoId).subscribe({
      next: (saldos) => {
        if (this.valores().produtoId === produtoId) this.saldos.set(saldos);
        this.carregandoSaldos.set(false);
      },
      error: () => this.carregandoSaldos.set(false),
    });
  }
}
