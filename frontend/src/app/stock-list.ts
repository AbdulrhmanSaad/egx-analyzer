import { DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from './api';
import { CompactPipe } from './compact.pipe';
import { IndexFilter, displayName, matchesMembership, sectorAr } from './labels';
import { MembershipFilter } from './membership-filter';
import { MarketSummary, StockListItem } from './models';
import { SessionPanel } from './session-panel';
import { Watchlist } from './watchlist';

type SortKey = 'symbol' | 'sector' | 'price' | 'changePercent' | 'volume' | 'marketCap' | 'priceEarnings';

@Component({
  selector: 'app-stock-list',
  imports: [DecimalPipe, FormsModule, RouterLink, CompactPipe, SessionPanel, MembershipFilter],
  template: `
    @if (error()) {
      <div class="card err">تعذّر الاتصال بالخادم. تأكد إن الـ API شغال على المنفذ 5089.</div>
    }

    @if (summary(); as s) {
      <app-session-panel [summary]="s" />
      <section class="summary">
        @for (box of boxes(s); track box.title) {
          <div class="card">
            <h3>{{ box.title }}</h3>
            @for (st of box.items; track st.symbol) {
              <a class="row" [routerLink]="['/stock', st.symbol]" [title]="nameOf(st)">
                <span><b>{{ st.symbol }}</b> <small class="muted nm">{{ nameOf(st) }}</small></span>
                <span class="num">{{ st.price | number:'1.2-2' }}</span>
                <span class="num" [class.up]="(st.changePercent ?? 0) >= 0" [class.down]="(st.changePercent ?? 0) < 0">
                  {{ st.changePercent | number:'1.2-2' }}%
                </span>
              </a>
            }
          </div>
        }
      </section>
    }

    <section class="card">
      <div class="filters">
        <input type="search" placeholder="ابحث بالرمز أو الاسم..." [ngModel]="search()" (ngModelChange)="search.set($event)">
        <select [ngModel]="sector()" (ngModelChange)="sector.set($event)">
          <option value="">كل القطاعات</option>
          @for (sec of sectors(); track sec) { <option [value]="sec">{{ sectorAr(sec) }}</option> }
        </select>
        <label class="chk">
          <input type="checkbox" [ngModel]="onlyWatch()" (ngModelChange)="onlyWatch.set($event)"> المتابَعة فقط ({{ watch.symbols().length }})
        </label>
        <span class="muted count">{{ rows().length }} سهم</span>
      </div>
      <div class="mf"><app-membership-filter [(index)]="indexFilter" [(sharia)]="shariaOnly" /></div>

      <div class="scroll">
        <table>
          <thead>
            <tr>
              <th></th>
              @for (c of cols; track c.key) {
                <th (click)="sortBy(c.key)" [class.right]="c.num">
                  {{ c.label }}
                  @if (sortKey() === c.key) { {{ asc() ? '▲' : '▼' }} }
                </th>
              }
            </tr>
          </thead>
          <tbody>
            @for (s of rows(); track s.symbol) {
              <tr (click)="open(s.symbol)">
                <td class="star" (click)="$event.stopPropagation(); watch.toggle(s.symbol)"
                    [class.on]="watch.has(s.symbol)" title="متابعة">{{ watch.has(s.symbol) ? '★' : '☆' }}</td>
                <td>
                  <b>{{ s.symbol }}</b>
                  @if (s.egx30) { <span class="tag t30">30</span> } @else if (s.egx70) { <span class="tag t70">70</span> }
                  @if (s.sharia) { <span class="tag tsh" title="ضمن مؤشر EGX33 الشرعي">☪</span> }
                  <div class="muted name" [title]="s.name">{{ nameOf(s) }}</div>
                </td>
                <td class="muted">{{ sectorAr(s.sector) }}</td>
                <td class="right"><span class="num">{{ s.price | number:'1.2-2' }}</span></td>
                <td class="right">
                  <span class="num" [class.up]="(s.changePercent ?? 0) >= 0" [class.down]="(s.changePercent ?? 0) < 0">
                    {{ s.changePercent === null ? '—' : (s.changePercent | number:'1.2-2') + '%' }}
                  </span>
                </td>
                <td class="right">{{ s.volume | compact }}</td>
                <td class="right">{{ s.marketCap | compact }}</td>
                <td class="right"><span class="num">{{ s.priceEarnings === null ? '—' : (s.priceEarnings | number:'1.1-1') }}</span></td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="muted empty">{{ loading() ? 'جاري التحميل...' : 'لا توجد نتائج' }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </section>
  `,
  styles: `
    .err { border-color: var(--down); margin-bottom: 16px; }
    .status { margin: 0 0 12px; }
    .dot { display: inline-block; width: 9px; height: 9px; border-radius: 50%; background: var(--muted); margin-inline-end: 4px; }
    .dot.on { background: var(--up); }
    .summary { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 16px; margin-bottom: 16px; }
    .row { display: grid; grid-template-columns: 1fr auto auto; gap: 12px; padding: 5px 0; color: var(--text);
      border-bottom: 1px solid var(--border); text-decoration: none; }
    .row:last-child { border-bottom: 0; }
    .nm { display: inline-block; max-width: 130px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; vertical-align: bottom; unicode-bidi: plaintext; }
    .row:hover { background: var(--card-2); }
    .mf { margin-bottom: 12px; }
    .tag { font-size: 10px; padding: 1px 6px; border-radius: 8px; margin-inline-start: 4px; vertical-align: middle; }
    .t30 { background: rgba(79,140,255,.25); color: #9bbcff; }
    .t70 { background: rgba(245,158,11,.2); color: #fbbf5c; }
    .tsh { background: rgba(34,197,94,.2); color: #6ee79a; }
    .filters { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; margin-bottom: 12px; }
    .filters input[type=search] { min-width: 240px; }
    .chk { display: flex; gap: 6px; align-items: center; }
    .count { margin-inline-start: auto; }
    .scroll { overflow-x: auto; }
    table { width: 100%; border-collapse: collapse; }
    th, td { padding: 9px 10px; text-align: start; border-bottom: 1px solid var(--border); white-space: nowrap; }
    th { color: var(--muted); font-weight: 600; cursor: pointer; user-select: none; position: sticky; top: 0; background: var(--card); }
    .right { text-align: end; }
    tbody tr { cursor: pointer; }
    tbody tr:hover { background: var(--card-2); }
    .name { font-size: 12px; max-width: 280px; overflow: hidden; text-overflow: ellipsis; unicode-bidi: plaintext; }
    .star { cursor: pointer; color: var(--muted); font-size: 18px; width: 32px; }
    .star.on { color: var(--warn); }
    .empty { text-align: center; padding: 28px; }
  `
})
export class StockList {
  private api = inject(Api);
  private router = inject(Router);
  protected watch = inject(Watchlist);

  protected error = signal(false);
  protected loading = computed(() => !this.error() && this.all().length === 0);
  protected search = signal('');
  protected sector = signal('');
  protected onlyWatch = signal(false);
  protected indexFilter = signal<IndexFilter>('');
  protected shariaOnly = signal(false);
  protected sortKey = signal<SortKey>('symbol');
  protected asc = signal(true);

  private all = signal<StockListItem[]>([]);
  protected summary = signal<MarketSummary | null>(null);

  constructor() {
    this.reload();
    // تحديث تلقائي كل دقيقة والتبويب ظاهر
    const timer = setInterval(() => { if (!document.hidden) this.reload(); }, 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  private reload() {
    this.api.stocks().subscribe({
      next: s => { this.all.set(s); this.error.set(false); },
      error: () => this.error.set(true)
    });
    this.api.summary().subscribe({ next: s => this.summary.set(s), error: () => { /* الخطأ بيظهر من طلب القائمة */ } });
  }

  protected readonly cols: { key: SortKey; label: string; num: boolean }[] = [
    { key: 'symbol', label: 'السهم', num: false },
    { key: 'sector', label: 'القطاع', num: false },
    { key: 'price', label: 'السعر', num: true },
    { key: 'changePercent', label: 'التغير', num: true },
    { key: 'volume', label: 'الحجم', num: true },
    { key: 'marketCap', label: 'القيمة السوقية', num: true },
    { key: 'priceEarnings', label: 'مكرر الربحية', num: true }
  ];

  protected sectors = computed(() => [...new Set(this.all().map(s => s.sector).filter((x): x is string => !!x))].sort());

  protected rows = computed(() => {
    const q = this.search().trim().toLowerCase();
    const sec = this.sector();
    const watchOnly = this.onlyWatch();
    const idx = this.indexFilter();
    const sharia = this.shariaOnly();
    const wl = this.watch.symbols();
    const key = this.sortKey();
    const dir = this.asc() ? 1 : -1;

    return this.all()
      .filter(s => (!q || s.symbol.toLowerCase().includes(q) || s.name.toLowerCase().includes(q)
          || (s.nameAr ?? '').includes(q))
        && (!sec || s.sector === sec) && (!watchOnly || wl.includes(s.symbol))
        && matchesMembership(s, idx, sharia))
      .sort((a, b) => {
        const x = a[key], y = b[key];
        if (x === null || x === undefined) return 1;   // القيم الفاضية دايمًا في الآخر
        if (y === null || y === undefined) return -1;
        return (typeof x === 'string' ? x.localeCompare(y as string) : (x as number) - (y as number)) * dir;
      });
  });

  protected readonly sectorAr = sectorAr;
  protected readonly nameOf = displayName;

  protected boxes(s: MarketSummary) {
    return [
      { title: '🟢 الأكثر ارتفاعًا', items: s.gainers },
      { title: '🔴 الأكثر انخفاضًا', items: s.losers },
      { title: '🔥 الأكثر نشاطًا (بالقيمة)', items: s.mostActive }
    ];
  }

  protected sortBy(key: SortKey) {
    if (this.sortKey() === key) this.asc.update(v => !v);
    else { this.sortKey.set(key); this.asc.set(key === 'symbol' || key === 'sector'); }
  }

  protected open(symbol: string) { this.router.navigate(['/stock', symbol]); }

  protected time(iso: string) {
    return new Date(iso).toLocaleTimeString('ar-EG', { hour: '2-digit', minute: '2-digit' });
  }
}
