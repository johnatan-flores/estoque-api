import { Routes } from '@angular/router';
import { autenticadoGuard, perfilGuard } from './core/http';

export const routes: Routes = [
  { path: 'login', title: 'Entrar · Estoque', loadComponent: () => import('./paginas/login').then((m) => m.LoginPage) },
  {
    path: '',
    canActivate: [autenticadoGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'saldos' },
      { path: 'saldos', title: 'Saldos · Estoque', loadComponent: () => import('./paginas/saldos').then((m) => m.SaldosPage) },
      { path: 'produtos', title: 'Produtos · Estoque', loadComponent: () => import('./paginas/produtos').then((m) => m.ProdutosPage) },
      { path: 'extrato', title: 'Extrato · Estoque', loadComponent: () => import('./paginas/extrato').then((m) => m.ExtratoPage) },
      {
        path: 'movimentar',
        title: 'Nova movimentação · Estoque',
        canActivate: [perfilGuard('Admin', 'Operador')],
        loadComponent: () => import('./paginas/movimentar').then((m) => m.MovimentarPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
