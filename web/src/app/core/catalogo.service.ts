import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { EstoqueApi } from './estoque-api.service';
import { Deposito, Produto } from './modelos';

/**
 * Cache de produtos e depósitos para selects e para trocar IDs por nomes no extrato.
 * Carrega até 200 produtos (limite de página da API); acima disso, o próximo passo é uma busca com autocomplete.
 */
@Injectable({ providedIn: 'root' })
export class CatalogoService {
  private readonly api = inject(EstoqueApi);

  readonly produtos = signal<Produto[]>([]);
  readonly depositos = signal<Deposito[]>([]);
  readonly carregado = signal(false);

  readonly produtosAtivos = computed(() => this.produtos().filter((p) => p.ativo));
  readonly depositosAtivos = computed(() => this.depositos().filter((d) => d.ativo));
  private readonly produtoPorId = computed(() => new Map(this.produtos().map((p) => [p.id, p])));
  private readonly depositoPorId = computed(() => new Map(this.depositos().map((d) => [d.id, d])));

  async carregar(forcar = false): Promise<void> {
    if (this.carregado() && !forcar) return;
    const [produtos, depositos] = await Promise.all([
      firstValueFrom(this.api.produtos(null, null, 1, 200)),
      firstValueFrom(this.api.depositos()),
    ]);
    this.produtos.set(produtos.itens);
    this.depositos.set(depositos);
    this.carregado.set(true);
  }

  produto(id: string | null): Produto | undefined {
    return id ? this.produtoPorId().get(id) : undefined;
  }

  nomeDeposito(id: string | null): string {
    if (!id) return '—';
    return this.depositoPorId().get(id)?.nome ?? 'Depósito removido';
  }
}
