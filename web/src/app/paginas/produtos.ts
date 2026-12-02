import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, inject, signal, viewChild } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Subject, debounceTime, distinctUntilChanged } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from '../core/auth.service';
import { AvisosService } from '../core/avisos.service';
import { CatalogoService } from '../core/catalogo.service';
import { EstoqueApi } from '../core/estoque-api.service';
import { Problema, lerProblema } from '../core/http';
import { Pagina, Produto } from '../core/modelos';

const TAMANHO_PAGINA = 20;

@Component({
  selector: 'app-produtos',
  imports: [DecimalPipe, ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cabecalho-pagina">
      <div>
        <h1>Produtos</h1>
        <p>{{ pagina()?.total ?? 0 }} produto(s) cadastrado(s).</p>
      </div>
      @if (auth.ehAdmin()) {
        <button type="button" class="botao primario" (click)="abrirCadastro()">Novo produto</button>
      }
    </div>

    @if (erro()) {
      <div class="erro-bloco" role="alert">{{ erro() }}</div>
    }

    <div class="barra-filtros">
      <div class="campo">
        <label for="busca-produto">Buscar</label>
        <input id="busca-produto" type="search" placeholder="SKU ou nome" (input)="buscas.next($any($event.target).value)" />
      </div>
      <div class="campo">
        <label for="situacao">Situação</label>
        <select id="situacao" (change)="mudarSituacao($any($event.target).value)">
          <option value="true">Ativos</option>
          <option value="false">Inativos</option>
          <option value="">Todos</option>
        </select>
      </div>
    </div>

    <div class="tabela-wrapper">
      <table class="tabela">
        <caption class="visualmente-oculto">Produtos</caption>
        <thead>
          <tr>
            <th scope="col">SKU</th>
            <th scope="col">Nome</th>
            <th scope="col">Unidade</th>
            <th scope="col" class="num">Estoque mínimo</th>
            <th scope="col">Situação</th>
            @if (auth.ehAdmin()) { <th scope="col"><span class="visualmente-oculto">Ações</span></th> }
          </tr>
        </thead>
        <tbody>
          @for (produto of pagina()?.itens ?? []; track produto.id) {
            <tr>
              <td class="sku">{{ produto.sku }}</td>
              <td class="quebra">{{ produto.nome }}</td>
              <td>{{ produto.unidade }}</td>
              <td class="num">{{ produto.estoqueMinimo | number: '1.0-3' }}</td>
              <td>
                <span class="selo" [class.sucesso]="produto.ativo">{{ produto.ativo ? 'Ativo' : 'Inativo' }}</span>
              </td>
              @if (auth.ehAdmin()) {
                <td class="num">
                  @if (produto.ativo) {
                    <button type="button" class="botao pequeno perigo" (click)="inativar(produto)">Inativar</button>
                  }
                </td>
              }
            </tr>
          } @empty {
            <tr><td [attr.colspan]="auth.ehAdmin() ? 6 : 5" class="vazio">{{ carregando() ? 'Carregando…' : 'Nenhum produto encontrado.' }}</td></tr>
          }
        </tbody>
      </table>
    </div>

    @if (pagina(); as p) {
      <div class="paginacao">
        <span>Página {{ p.numeroPagina }} de {{ totalPaginas() }}</span>
        <div class="acoes">
          <button type="button" class="botao pequeno" [disabled]="p.numeroPagina <= 1" (click)="irPara(p.numeroPagina - 1)">Anterior</button>
          <button type="button" class="botao pequeno" [disabled]="p.numeroPagina >= totalPaginas()" (click)="irPara(p.numeroPagina + 1)">Próxima</button>
        </div>
      </div>
    }

    <dialog #dialogo aria-labelledby="titulo-cadastro" (close)="problemaCadastro.set(null)">
      <form [formGroup]="form" (ngSubmit)="salvar()">
        <h2 id="titulo-cadastro">Novo produto</h2>
        @if (problemaCadastro()?.mensagem; as mensagem) {
          <div class="erro-bloco" role="alert">{{ mensagem }}</div>
        }
        <div class="campo">
          <label for="sku">SKU</label>
          <input id="sku" formControlName="sku" placeholder="Ex.: MOU-002" [class.invalido]="invalido('sku')" />
          <span class="ajuda">Letras, números, ponto, hífen e sublinhado. Salvo em maiúsculas.</span>
          @if (erroDeCampo('sku'); as msg) { <span class="erro-campo">{{ msg }}</span> }
        </div>
        <div class="campo">
          <label for="nome">Nome</label>
          <input id="nome" formControlName="nome" [class.invalido]="invalido('nome')" />
          @if (erroDeCampo('nome'); as msg) { <span class="erro-campo">{{ msg }}</span> }
        </div>
        <div class="grade-2">
          <div class="campo">
            <label for="unidade">Unidade</label>
            <input id="unidade" formControlName="unidade" placeholder="UN, KG, M" [class.invalido]="invalido('unidade')" />
            @if (erroDeCampo('unidade'); as msg) { <span class="erro-campo">{{ msg }}</span> }
          </div>
          <div class="campo">
            <label for="minimo">Estoque mínimo</label>
            <input id="minimo" type="number" min="0" step="0.001" formControlName="estoqueMinimo" [class.invalido]="invalido('estoqueMinimo')" />
            @if (erroDeCampo('estoqueMinimo'); as msg) { <span class="erro-campo">{{ msg }}</span> }
          </div>
        </div>
        <div class="acoes-dialogo">
          <button type="button" class="botao" (click)="dialogo.close()">Cancelar</button>
          <button type="submit" class="botao primario" [disabled]="salvando()">{{ salvando() ? 'Salvando…' : 'Salvar' }}</button>
        </div>
      </form>
    </dialog>
  `,
  styles: `
    .grade-2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
  `,
})
export class ProdutosPage {
  private readonly api = inject(EstoqueApi);
  private readonly catalogo = inject(CatalogoService);
  private readonly avisos = inject(AvisosService);
  protected readonly auth = inject(AuthService);
  private readonly dialogo = viewChild.required<ElementRef<HTMLDialogElement>>('dialogo');

  protected readonly pagina = signal<Pagina<Produto> | null>(null);
  protected readonly carregando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly salvando = signal(false);
  protected readonly problemaCadastro = signal<Problema | null>(null);
  protected readonly buscas = new Subject<string>();

  private busca = '';
  private ativo: boolean | null = true;

  protected readonly form = inject(NonNullableFormBuilder).group({
    sku: ['', [Validators.required, Validators.maxLength(40), Validators.pattern(/^[A-Za-z0-9._-]+$/)]],
    nome: ['', [Validators.required, Validators.maxLength(200)]],
    unidade: ['UN', [Validators.required, Validators.maxLength(10)]],
    estoqueMinimo: [0, [Validators.required, Validators.min(0)]],
  });

  constructor() {
    this.buscas.pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed()).subscribe((termo) => {
      this.busca = termo;
      this.irPara(1);
    });
    this.irPara(1);
  }

  protected totalPaginas(): number {
    const p = this.pagina();
    return p ? Math.max(1, Math.ceil(p.total / p.tamanhoPagina)) : 1;
  }

  protected mudarSituacao(valor: string): void {
    this.ativo = valor === '' ? null : valor === 'true';
    this.irPara(1);
  }

  protected irPara(numero: number): void {
    this.carregando.set(true);
    this.erro.set(null);
    this.api.produtos(this.busca || null, this.ativo, numero, TAMANHO_PAGINA).subscribe({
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

  protected abrirCadastro(): void {
    this.form.reset();
    this.problemaCadastro.set(null);
    this.dialogo().nativeElement.showModal();
  }

  protected salvar(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.salvando.set(true);
    this.problemaCadastro.set(null);
    this.api.criarProduto({ ...this.form.getRawValue(), categoriaId: null }).subscribe({
      next: (produto) => {
        this.salvando.set(false);
        this.dialogo().nativeElement.close();
        this.avisos.sucesso(`Produto ${produto.sku} cadastrado.`);
        void this.catalogo.carregar(true);
        this.irPara(1);
      },
      error: (e) => {
        this.salvando.set(false);
        this.problemaCadastro.set(lerProblema(e));
      },
    });
  }

  protected inativar(produto: Produto): void {
    if (!confirm(`Inativar ${produto.sku}? Produtos inativos não aceitam movimentações.`)) return;
    this.api.inativarProduto(produto.id).subscribe({
      next: () => {
        this.avisos.sucesso(`Produto ${produto.sku} inativado.`);
        void this.catalogo.carregar(true);
        this.irPara(this.pagina()?.numeroPagina ?? 1);
      },
      error: (e) => this.avisos.erro(lerProblema(e).mensagem),
    });
  }

  protected invalido(campo: keyof typeof this.form.controls): boolean {
    const controle = this.form.controls[campo];
    return (controle.touched && controle.invalid) || !!this.problemaCadastro()?.campos[campo];
  }

  /** Erro do campo: primeiro o retornado pela API (400), depois a validação local. */
  protected erroDeCampo(campo: keyof typeof this.form.controls): string | null {
    const daApi = this.problemaCadastro()?.campos[campo]?.[0];
    if (daApi) return daApi;
    const controle = this.form.controls[campo];
    if (!controle.touched || controle.valid) return null;
    if (controle.hasError('required')) return 'Campo obrigatório.';
    if (controle.hasError('pattern')) return 'Use apenas letras, números, ponto, hífen e sublinhado.';
    if (controle.hasError('min')) return 'Não pode ser negativo.';
    if (controle.hasError('maxlength')) return 'Texto muito longo.';
    return 'Valor inválido.';
  }
}
