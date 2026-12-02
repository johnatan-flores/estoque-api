import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { Perfil } from './modelos';

/** Anexa o Bearer token e encerra a sessão quando a API responde 401. */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = req.url.startsWith('/api/') && !req.url.startsWith('/api/auth/') ? auth.token : null;
  const requisicao = token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(requisicao).pipe(
    catchError((erro: unknown) => {
      if (erro instanceof HttpErrorResponse && erro.status === 401 && token) auth.sair();
      return throwError(() => erro);
    }),
  );
};

export const autenticadoGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.token ? true : inject(Router).createUrlTree(['/login']);
};

/** Bloqueia rotas por perfil. A API também valida: o front só evita telas inúteis. */
export function perfilGuard(...perfis: Perfil[]): CanActivateFn {
  return () => {
    const auth = inject(AuthService);
    return auth.temPerfil(...perfis) ? true : inject(Router).createUrlTree(['/saldos']);
  };
}

export interface Problema {
  status: number;
  titulo: string;
  mensagem: string;
  codigo: string | null;
  /** Erros por campo (validação 400), com chaves em camelCase para casar com o formulário. */
  campos: Record<string, string[]>;
}

/** Converte qualquer erro HTTP em algo exibível, lendo o ProblemDetails (RFC 9457) da API. */
export function lerProblema(erro: unknown): Problema {
  if (!(erro instanceof HttpErrorResponse)) {
    return { status: 0, titulo: 'Erro', mensagem: erro instanceof Error ? erro.message : 'Erro inesperado.', codigo: null, campos: {} };
  }
  if (erro.status === 0) {
    return { status: 0, titulo: 'Sem conexão', mensagem: 'Não foi possível falar com a API. Ela está no ar?', codigo: null, campos: {} };
  }

  const corpo = typeof erro.error === 'object' && erro.error !== null ? erro.error : {};
  const campos: Record<string, string[]> = {};
  for (const [chave, mensagens] of Object.entries((corpo.errors ?? {}) as Record<string, string[]>)) {
    campos[chave.charAt(0).toLowerCase() + chave.slice(1)] = mensagens;
  }

  const mensagemPadrao: Record<number, string> = {
    403: 'Seu perfil não tem permissão para esta operação.',
    404: 'Registro não encontrado.',
    500: 'Erro interno na API. Tente novamente.',
  };
  const primeiraMensagemDeCampo = Object.values(campos)[0]?.[0];

  return {
    status: erro.status,
    titulo: corpo.title ?? `Erro ${erro.status}`,
    mensagem: corpo.detail ?? primeiraMensagemDeCampo ?? mensagemPadrao[erro.status] ?? 'A requisição não pôde ser concluída.',
    codigo: corpo.codigo ?? null,
    campos,
  };
}
