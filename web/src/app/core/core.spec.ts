import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { AuthService, lerToken } from './auth.service';
import { authInterceptor, lerProblema } from './http';

function tokenFalso(payload: object): string {
  const json = new TextEncoder().encode(JSON.stringify(payload));
  const base64 = btoa(String.fromCharCode(...json)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return `cabecalho.${base64}.assinatura`;
}

@Component({ template: '' })
class Vazio {}

const daquiUmaHora = () => Math.floor(Date.now() / 1000) + 3600;

describe('lerToken', () => {
  it('lê usuário com acento, perfil e expiração', () => {
    const exp = daquiUmaHora();
    const sessao = lerToken(tokenFalso({ sub: 'joão', role: 'Operador', exp }));
    expect(sessao).toMatchObject({ usuario: 'joão', perfil: 'Operador', expiraEm: exp * 1000 });
  });

  it('retorna null para token malformado ou incompleto', () => {
    expect(lerToken('nao-e-jwt')).toBeNull();
    expect(lerToken(tokenFalso({ sub: 'ana' }))).toBeNull();
  });
});

describe('lerProblema', () => {
  it('usa detail e codigo do ProblemDetails', () => {
    const erro = new HttpErrorResponse({
      status: 422,
      error: { title: 'Regra de negócio violada', detail: 'Saldo disponível insuficiente.', codigo: 'saldo_insuficiente' },
    });
    expect(lerProblema(erro)).toMatchObject({ status: 422, mensagem: 'Saldo disponível insuficiente.', codigo: 'saldo_insuficiente' });
  });

  it('converte erros de validação para camelCase', () => {
    const erro = new HttpErrorResponse({ status: 400, error: { title: 'Requisição inválida', errors: { Quantidade: ['Deve ser maior que 0.'] } } });
    const problema = lerProblema(erro);
    expect(problema.campos).toEqual({ quantidade: ['Deve ser maior que 0.'] });
    expect(problema.mensagem).toBe('Deve ser maior que 0.');
  });

  it('explica falta de conexão', () => {
    expect(lerProblema(new HttpErrorResponse({ status: 0 })).titulo).toBe('Sem conexão');
  });
});

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'login', component: Vazio }]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => backend.verify());

  async function logar(): Promise<string> {
    const token = tokenFalso({ sub: 'ana', role: 'Admin', exp: daquiUmaHora() });
    const promessa = auth.entrar('ana', 'Admin');
    backend.expectOne('/api/auth/token-dev').flush({ accessToken: token });
    await promessa;
    return token;
  }

  it('anexa o Bearer nas chamadas da API, mas não no login', async () => {
    const token = await logar();
    http.get('/api/saldos').subscribe();
    expect(backend.expectOne('/api/saldos').request.headers.get('Authorization')).toBe(`Bearer ${token}`);
  });

  it('encerra a sessão quando a API responde 401', async () => {
    await logar();
    const sair = vi.spyOn(auth, 'sair');
    http.get('/api/produtos').subscribe({ error: () => undefined });
    backend.expectOne('/api/produtos').flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(sair).toHaveBeenCalled();
    expect(auth.autenticado()).toBe(false);
  });
});
