import { Component, Injectable, inject, signal } from '@angular/core';

export interface Aviso {
  id: number;
  tipo: 'sucesso' | 'erro';
  texto: string;
}

@Injectable({ providedIn: 'root' })
export class AvisosService {
  private proximoId = 1;
  readonly avisos = signal<Aviso[]>([]);

  sucesso(texto: string): void {
    this.mostrar('sucesso', texto);
  }

  erro(texto: string): void {
    this.mostrar('erro', texto);
  }

  fechar(id: number): void {
    this.avisos.update((lista) => lista.filter((a) => a.id !== id));
  }

  private mostrar(tipo: Aviso['tipo'], texto: string): void {
    const aviso = { id: this.proximoId++, tipo, texto };
    this.avisos.update((lista) => [...lista.slice(-3), aviso]);
    setTimeout(() => this.fechar(aviso.id), tipo === 'erro' ? 7000 : 4000);
  }
}

@Component({
  selector: 'app-avisos',
  template: `
    <div class="avisos" aria-live="polite">
      @for (aviso of avisos.avisos(); track aviso.id) {
        <div class="aviso" [class.erro]="aviso.tipo === 'erro'" role="status">
          <span>{{ aviso.texto }}</span>
          <button type="button" class="fechar" (click)="avisos.fechar(aviso.id)" aria-label="Fechar aviso">×</button>
        </div>
      }
    </div>
  `,
  styles: `
    .avisos { position: fixed; right: 16px; bottom: 16px; display: grid; gap: 8px; z-index: 50; max-width: min(420px, calc(100vw - 32px)); }
    .aviso {
      display: flex; gap: 12px; align-items: start; justify-content: space-between;
      padding: 12px 14px; border-radius: var(--raio); background: var(--superficie);
      border: 1px solid var(--borda); border-left: 3px solid var(--sucesso); box-shadow: var(--sombra);
      font-size: 0.875rem;
    }
    .aviso.erro { border-left-color: var(--perigo); }
    .fechar { background: none; border: 0; color: var(--texto-suave); font-size: 1.1rem; line-height: 1; cursor: pointer; padding: 0 2px; }
  `,
})
export class AvisosComponent {
  protected readonly avisos = inject(AvisosService);
}
