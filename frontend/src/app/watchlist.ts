import { Injectable, signal } from '@angular/core';

const KEY = 'egx.watchlist';

@Injectable({ providedIn: 'root' })
export class Watchlist {
  readonly symbols = signal<string[]>(this.load());

  has(symbol: string) { return this.symbols().includes(symbol); }

  toggle(symbol: string) {
    const cur = this.symbols();
    const next = cur.includes(symbol) ? cur.filter(s => s !== symbol) : [...cur, symbol];
    this.symbols.set(next);
    try { localStorage.setItem(KEY, JSON.stringify(next)); } catch { /* التخزين غير متاح */ }
  }

  private load(): string[] {
    try {
      const v = JSON.parse(localStorage.getItem(KEY) ?? '[]');
      return Array.isArray(v) ? v.filter(x => typeof x === 'string') : [];
    } catch { return []; }
  }
}
