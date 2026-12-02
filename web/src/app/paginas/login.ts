import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { lerProblema } from '../core/http';
import { Perfil } from '../core/modelos';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="tela">
      <section class="painel cartao">
        <div class="marca">
          <span class="logo" aria-hidden="true">E</span>
          <div>
            <h1>Estoque</h1>
            <p class="suave">Painel de gestão multi-depósito</p>
          </div>
        </div>

        @if (erro()) {
          <div class="erro-bloco" role="alert">{{ erro() }}</div>
        }

        <form [formGroup]="form" (ngSubmit)="entrar()">
          <div class="campo">
            <label for="usuario">Usuário</label>
            <input id="usuario" formControlName="usuario" autocomplete="username" [class.invalido]="form.controls.usuario.touched && form.controls.usuario.invalid" />
            @if (form.controls.usuario.touched && form.controls.usuario.invalid) {
              <span class="erro-campo">Informe um nome de usuário.</span>
            }
          </div>

          <fieldset class="campo perfis">
            <legend>Perfil</legend>
            @for (opcao of perfis; track opcao.valor) {
              <label class="perfil" [class.selecionado]="form.controls.perfil.value === opcao.valor">
                <input type="radio" formControlName="perfil" [value]="opcao.valor" />
                <span class="titulo">{{ opcao.valor }}</span>
                <span class="descricao">{{ opcao.descricao }}</span>
              </label>
            }
          </fieldset>

          <button type="submit" class="botao primario" [disabled]="enviando()">
            {{ enviando() ? 'Entrando…' : 'Entrar' }}
          </button>
        </form>

        <p class="aviso-dev">
          Login de demonstração: usa o endpoint <code>/api/auth/token-dev</code>, disponível só com a API em ambiente
          Development. Em produção, a autenticação viria de um provedor de identidade.
        </p>
      </section>
    </main>
  `,
  styles: `
    .tela { min-height: 100vh; display: grid; place-items: center; padding: 16px; }
    .painel { width: min(420px, 100%); padding: 28px; display: grid; gap: 20px; box-shadow: var(--sombra); }
    .marca { display: flex; gap: 12px; align-items: center; }
    .marca p { margin: 2px 0 0; font-size: 0.875rem; }
    .logo { display: grid; place-items: center; width: 42px; height: 42px; border-radius: 10px; background: var(--destaque); color: #fff; font-weight: 800; font-size: 1.2rem; }
    form { display: grid; gap: 16px; }
    .perfis { border: 0; padding: 0; margin: 0; }
    legend { font-size: 0.8rem; font-weight: 600; color: var(--texto-suave); margin-bottom: 4px; padding: 0; }
    .perfil {
      display: grid; grid-template-columns: auto 1fr; column-gap: 10px; align-items: center;
      padding: 10px 12px; border: 1px solid var(--borda); border-radius: 6px; cursor: pointer;
      color: var(--texto) !important; font-weight: 400 !important; font-size: 0.9rem !important;
    }
    .perfil + .perfil { margin-top: 6px; }
    .perfil.selecionado { border-color: var(--destaque); background: var(--destaque-fundo); }
    .perfil input { width: auto; min-height: 0; grid-row: span 2; accent-color: var(--destaque); }
    .perfil .titulo { font-weight: 600; }
    .perfil .descricao { color: var(--texto-suave); font-size: 0.8rem; }
    .aviso-dev { margin: 0; font-size: 0.78rem; color: var(--texto-suave); }
    code { font-family: var(--fonte-mono); font-size: 0.75rem; }
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly perfis: { valor: Perfil; descricao: string }[] = [
    { valor: 'Admin', descricao: 'Tudo, inclusive cadastros e ajuste de inventário' },
    { valor: 'Operador', descricao: 'Entradas, saídas, transferências e estornos' },
    { valor: 'Leitor', descricao: 'Somente consulta' },
  ];

  protected readonly form = inject(NonNullableFormBuilder).group({
    usuario: ['', [Validators.required, Validators.maxLength(120)]],
    perfil: ['Operador' as Perfil, Validators.required],
  });
  protected readonly enviando = signal(false);
  protected readonly erro = signal<string | null>(null);

  constructor() {
    if (this.auth.token) void this.router.navigate(['/saldos']);
  }

  async entrar(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.enviando.set(true);
    this.erro.set(null);
    try {
      const { usuario, perfil } = this.form.getRawValue();
      await this.auth.entrar(usuario.trim(), perfil);
      await this.router.navigate(['/saldos']);
    } catch (e) {
      const problema = lerProblema(e);
      this.erro.set(problema.status === 404
        ? 'Login de demonstração indisponível: a API não está em ambiente Development.'
        : problema.mensagem);
    } finally {
      this.enviando.set(false);
    }
  }
}
