import { Injectable, effect, signal } from '@angular/core';

const KEY_BUDGET = 'egx.budget';
const KEY_FEE = 'egx.commission';

function read(key: string, fallback: number, min: number, max: number): number {
  try {
    const v = Number(localStorage.getItem(key));
    return Number.isFinite(v) && v >= min && v <= max && localStorage.getItem(key) !== null ? v : fallback;
  } catch { return fallback; }
}

/** ميزانية المستخدم ونسبة العمولة، مشتركة بين كل الحاسبات ومحفوظة في المتصفح. */
@Injectable({ providedIn: 'root' })
export class BudgetState {
  readonly budget = signal(read(KEY_BUDGET, 10_000, 0, 1e9));
  /** عمولة الشراء/البيع لكل جهة بالنسبة المئوية (الافتراضي 0 لحد ما المستخدم يكتب عمولة شركته). */
  readonly commission = signal(read(KEY_FEE, 0, 0, 5));

  constructor() {
    effect(() => this.save(KEY_BUDGET, this.budget()));
    effect(() => this.save(KEY_FEE, this.commission()));
  }

  private save(key: string, v: number) {
    try { localStorage.setItem(key, String(v)); } catch { /* التخزين غير متاح */ }
  }
}

export interface BudgetResult {
  shares: number;
  cost: number;
  leftover: number;
  /** ربح/خسارة بالجنيه والنسبة (من تكلفة الشراء) عند سعر خروج معين، بعد عمولة الشراء والبيع. */
  at: (exitPrice: number) => { pnl: number; pct: number };
}

/** عدد الأسهم اللي الميزانية تشتريها وربح/خسارة كل سيناريو. أرقام تقديرية: مفيش ضرائب ولا رسوم غير العمولة المكتوبة. */
export function sizePosition(budget: number, price: number, commissionPct: number): BudgetResult {
  const fee = commissionPct / 100;
  const shares = price > 0 && budget > 0 ? Math.floor(budget / (price * (1 + fee))) : 0;
  const cost = shares * price * (1 + fee);
  return {
    shares,
    cost,
    leftover: Math.max(0, budget - cost),
    at: (exit: number) => {
      const proceeds = shares * exit * (1 - fee);
      const pnl = proceeds - cost;
      return { pnl, pct: cost > 0 ? (pnl / cost) * 100 : 0 };
    }
  };
}
