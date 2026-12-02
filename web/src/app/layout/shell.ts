import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { AvisosService } from '../core/avisos.service';
import { CatalogoService } from '../core/catalogo.service';
import { lerProblema } from '../core/http';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="layout">
      <header class="topo">
        <a routerLink="/saldos" class="marca" aria-label="Estoque, início">
          <span class="logo" aria-hidden="true">E</span>
          <span>Estoque</span>
        </a>

        <nav class="navegacao" aria-label="Principal">
          <a routerLink="/saldos" routerLinkActive="ativo">Saldos</a>
          <a routerLink="/produtos" routerLinkActive="ativo">Produtos</a>
          <a routerLink="/extrato" routerLinkActive="ativo">Extrato</a>
          @if (auth.podeMovimentar()) {
            <a routerLink="/movimentar" routerLinkActive="ativo" class="nav-acao">+ Movimentar</a>
          }
        </nav>

        <div class="usuario">
          <span class="nome">{{ auth.usuario() }}</span>
          <span class="selo destaque">{{ auth.perfil() }}</span>
          <button type="button" class="botao pequeno" (click)="auth.sair()">Sair</button>
        </div>
      </header>

      <main class="conteudo">
        @if (pronto()) {
          <router-outlet />
        } @else {
          <p class="vazio">Carregando catálogo…</p>
        }
      </main>
    </div>
  `,
  styles: `
    .layout { min-height: 100vh; display: grid; grid-template-rows: auto 1fr; grid-template-columns: minmax(0, 1fr); }
    .topo {
      position: sticky; top: 0; z-index: 10;
      display: flex; flex-wrap: wrap; align-items: center; gap: 8px 24px;
      padding: 10px 24px; background: var(--superficie); border-bottom: 1px solid var(--borda);
    }
    .marca { display: flex; align-items: center; gap: 10px; color: var(--texto); text-decoration: none; font-weight: 700; }
    .logo {
      display: grid; place-items: center; width: 30px; height: 30px; border-radius: 7px;
      background: var(--destaque); color: #fff; font-weight: 800; font-size: 0.95rem;
    }
    .navegacao { display: flex; gap: 4px; flex: 1; overflow-x: auto; }
    .navegacao a {
      padding: 7px 12px; border-radius: 6px; color: var(--texto-suave);
      text-decoration: none; font-weight: 600; font-size: 0.9rem; white-space: nowrap;
    }
    .navegacao a:hover { background: var(--superficie-2); color: var(--texto); }
    .navegacao a.ativo { background: var(--destaque-fundo); color: var(--destaque); }
    .nav-acao { margin-left: auto; }
    .usuario { display: flex; align-items: center; gap: 8px; font-size: 0.875rem; }
    .nome { font-weight: 600; }
    .conteudo { min-width: 0; width: 100%; max-width: 1200px; margin: 0 auto; padding: 24px; }

    @media (max-width: 720px) {
      .topo { padding: 10px 16px; }
      .navegacao { order: 3; flex-basis: 100%; }
      .nav-acao { margin-left: 0; }
      .usuario { margin-left: auto; }
      .conteudo { padding: 16px; }
    }
  `,
})
export class Shell {
  protected readonly auth = inject(AuthService);
  private readonly catalogo = inject(CatalogoService);
  private readonly avisos = inject(AvisosService);
  protected readonly pronto = signal(false);

  constructor() {
    this.catalogo.carregar()
      .catch((erro) => this.avisos.erro(lerProblema(erro).mensagem))
      .finally(() => this.pronto.set(true));
  }
}
