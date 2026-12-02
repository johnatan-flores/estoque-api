import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Perfil } from './modelos';

const CHAVE_SESSAO = 'estoque.token';

export interface Sessao {
  token: string;
  usuario: string;
  perfil: Perfil;
  expiraEm: number; // epoch em ms
}

/** Lê usuário, perfil e expiração do payload do JWT. A assinatura é validada pela API, não aqui. */
export function lerToken(token: string): Sessao | null {
  try {
    const base64 = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const comPadding = base64.padEnd(base64.length + ((4 - (base64.length % 4)) % 4), '=');
    const bytes = Uint8Array.from(atob(comPadding), (c) => c.charCodeAt(0));
    const json = JSON.parse(new TextDecoder().decode(bytes));
    if (!json.sub || !json.role || !json.exp) return null;
    return { token, usuario: json.sub, perfil: json.role as Perfil, expiraEm: json.exp * 1000 };
  } catch {
    return null;
  }
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  // sessionStorage: o token some ao fechar a aba, reduzindo a janela de exposição.
  private readonly sessao = signal<Sessao | null>(this.restaurar());

  readonly usuario = computed(() => this.sessao()?.usuario ?? null);
  readonly perfil = computed(() => this.sessao()?.perfil ?? null);
  readonly autenticado = computed(() => this.sessao() !== null);
  readonly podeMovimentar = computed(() => this.temPerfil('Admin', 'Operador'));
  readonly ehAdmin = computed(() => this.temPerfil('Admin'));

  get token(): string | null {
    const atual = this.sessao();
    if (atual && atual.expiraEm <= Date.now()) {
      this.sair();
      return null;
    }
    return atual?.token ?? null;
  }

  temPerfil(...perfis: Perfil[]): boolean {
    const perfil = this.sessao()?.perfil;
    return !!perfil && perfis.includes(perfil);
  }

  /** Login de desenvolvimento: só funciona com a API em ambiente Development. */
  async entrar(usuario: string, perfil: Perfil): Promise<void> {
    const resposta = await firstValueFrom(
      this.http.post<{ accessToken: string }>('/api/auth/token-dev', { usuario, perfil }),
    );
    const sessao = lerToken(resposta.accessToken);
    if (!sessao) throw new Error('Token recebido em formato inesperado.');
    this.guardar(sessao);
  }

  sair(): void {
    this.guardar(null);
    void this.router.navigate(['/login']);
  }

  private guardar(sessao: Sessao | null): void {
    this.sessao.set(sessao);
    try {
      if (sessao) sessionStorage.setItem(CHAVE_SESSAO, sessao.token);
      else sessionStorage.removeItem(CHAVE_SESSAO);
    } catch {
      // armazenamento indisponível (modo privado restrito): a sessão vive só em memória
    }
  }

  private restaurar(): Sessao | null {
    try {
      const token = sessionStorage.getItem(CHAVE_SESSAO);
      const sessao = token ? lerToken(token) : null;
      return sessao && sessao.expiraEm > Date.now() ? sessao : null;
    } catch {
      return null;
    }
  }
}
