import { DecimalPipe } from '@angular/common';
import { Component, DestroyRef, ElementRef, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from './api';
import { CompactPipe } from './compact.pipe';
import { IndexFilter, displayName, matchesMembership, sectorAr } from './labels';
import { MembershipFilter } from './membership-filter';
import { StockListItem } from './models';
import { heatColor, squarify } from './treemap';

type SizeBy = 'cap' | 'value';

interface Tile { s: StockListItem; x: number; y: number; w: number; h: number; color: string; }
interface SectorBox {
  name: string; x: number; y: number; w: number; h: number;
  header: number; change: number | null; tiles: Tile[];
}

const HEADER = 18;

@Component({
  selector: 'app-heatmap',
  imports: [DecimalPipe, FormsModule, RouterLink, CompactPipe, MembershipFilter],
  template: `
    <a routerLink="/" class="back">← كل الأسهم</a>
    <h1>🗺️ الخريطة الحرارية</h1>
    <p class="muted">كل مربع = سهم. المساحة حسب {{ sizeBy() === 'cap' ? 'القيمة السوقية' : 'قيمة التداول اليوم' }}، واللون حسب نسبة التغير اليوم. الأسعار متأخرة 15 دقيقة.</p>

    <div class="controls">
      <label>المساحة حسب:
        <select [ngModel]="sizeBy()" (ngModelChange)="sizeBy.set($event)">
          <option value="cap">القيمة السوقية</option>
          <option value="value">قيمة التداول</option>
        </select>
      </label>
      <label>القطاع:
        <select [ngModel]="sector()" (ngModelChange)="sector.set($event)">
          <option value="">كل القطاعات</option>
          @for (sec of sectors(); track sec) { <option [value]="sec">{{ sectorAr(sec) }}</option> }
        </select>
      </label>
      <div class="scale" aria-label="مقياس الألوان">
        <span class="down">-5%</span>
        <div class="grad"></div>
        <span class="up">+5%</span>
      </div>
    </div>
    <div class="mf"><app-membership-filter [(index)]="indexFilter" [(sharia)]="shariaOnly" /></div>

    <div class="info card">
      @if (hover(); as h) {
        <b>{{ h.symbol }}</b> · {{ nameOf(h) }} · {{ sectorAr(h.sector) }}
        @if (h.egx30) { · EGX30 } @else if (h.egx70) { · EGX70 }@if (h.sharia) { · ☪ شرعي }
        · السعر <span class="num">{{ h.price | number:'1.2-2' }}</span>
        · <span class="num" [class.up]="(h.changePercent ?? 0) >= 0" [class.down]="(h.changePercent ?? 0) < 0">{{ h.changePercent | number:'1.2-2' }}%</span>
        · قيمة سوقية {{ h.marketCap | compact }}
        · قيمة التداول {{ valueOf(h) | compact }}
      } @else { <span class="muted">مرّر الماوس على أي سهم لعرض تفاصيله، واضغط عليه لفتح صفحته.</span> }
    </div>

    <div #host class="host" [style.height.px]="height()">
      @for (sec of layout(); track sec.name) {
        <div class="sector" [style.left.px]="sec.x" [style.top.px]="sec.y" [style.width.px]="sec.w" [style.height.px]="sec.h">
          @if (sec.header) {
            <div class="sec-head" [style.height.px]="sec.header">
              {{ sectorAr(sec.name) }}
              @if (sec.change !== null) {
                <span class="num" [class.up]="sec.change >= 0" [class.down]="sec.change < 0">{{ sec.change >= 0 ? '+' : '' }}{{ sec.change | number:'1.2-2' }}%</span>
              }
            </div>
          }
          @for (t of sec.tiles; track t.s.symbol) {
            <div class="tile" [style.left.px]="t.x - sec.x" [style.top.px]="t.y - sec.y"
                 [style.width.px]="t.w" [style.height.px]="t.h" [style.background]="t.color"
                 (mouseenter)="hover.set(t.s)" (mouseleave)="hover.set(null)" (click)="open(t.s.symbol)">
              @if (t.w > 34 && t.h > 20) {
                <span class="sym" [style.font-size.px]="fontFor(t)">{{ t.s.symbol }}</span>
                @if (t.h > 38 && t.w > 46) {
                  <span class="chg num" [style.font-size.px]="fontFor(t) * 0.8">{{ (t.s.changePercent ?? 0) >= 0 ? '+' : '' }}{{ t.s.changePercent | number:'1.2-2' }}%</span>
                }
              }
            </div>
          }
        </div>
      } @empty {
        <div class="muted empty">{{ loaded() ? 'مفيش بيانات للعرض.' : 'جاري التحميل...' }}</div>
      }
    </div>
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 8px; }
    h1 { margin: 0 0 4px; }
    .controls { display: flex; flex-wrap: wrap; gap: 18px; align-items: center; margin: 12px 0; }
    .scale { display: flex; align-items: center; gap: 8px; margin-inline-start: auto; font-size: 13px; direction: ltr; }
    .grad { width: 160px; height: 10px; border-radius: 5px; direction: ltr;
      background: linear-gradient(90deg, rgb(220,38,38), rgb(42,50,71), rgb(22,163,74)); }
    .mf { margin-bottom: 10px; }
    .info { padding: 8px 14px; margin-bottom: 10px; min-height: 40px; }
    .host { position: relative; width: 100%; direction: ltr; background: var(--card); border: 1px solid var(--border);
      border-radius: 12px; overflow: hidden; }
    .sector { position: absolute; border: 1px solid var(--bg); overflow: hidden; }
    .sec-head { position: absolute; inset-inline: 0; top: 0; padding: 0 6px; font-size: 11px; line-height: 18px; color: #c7cfe0;
      background: rgba(13,18,32,.85); white-space: nowrap; overflow: hidden; z-index: 1; direction: rtl; display: flex; gap: 8px; }
    .tile { position: absolute; border: 1px solid var(--bg); overflow: hidden; cursor: pointer;
      display: flex; flex-direction: column; align-items: center; justify-content: center; line-height: 1.15;
      color: #fff; box-sizing: border-box; }
    .tile:hover { outline: 2px solid #fff; z-index: 2; }
    .sym { font-weight: 700; }
    .chg { opacity: .95; }
    .empty { padding: 40px; text-align: center; direction: rtl; }
  `
})
export class Heatmap {
  private api = inject(Api);
  private router = inject(Router);

  protected readonly sectorAr = sectorAr;
  protected readonly nameOf = displayName;

  protected stocks = signal<StockListItem[]>([]);
  protected loaded = signal(false);
  protected sizeBy = signal<SizeBy>('cap');
  protected sector = signal('');
  protected indexFilter = signal<IndexFilter>('');
  protected shariaOnly = signal(false);
  protected hover = signal<StockListItem | null>(null);
  private width = signal(0);

  private host = viewChild<ElementRef<HTMLDivElement>>('host');

  protected sectors = computed(() => [...new Set(this.stocks().map(s => s.sector).filter((x): x is string => !!x))].sort());
  protected height = computed(() => Math.round(Math.min(760, Math.max(420, this.width() * 0.56))));

  protected layout = computed<SectorBox[]>(() => {
    const w = this.width(), h = this.height();
    if (!w) return [];
    const by = this.sizeBy();
    const sec = this.sector();
    const idx = this.indexFilter();
    const sharia = this.shariaOnly();

    const groups = new Map<string, StockListItem[]>();
    for (const s of this.stocks()) {
      if (sec && s.sector !== sec) continue;
      if (!matchesMembership(s, idx, sharia)) continue;
      if (this.sizeValue(s, by) <= 0) continue;
      const key = s.sector ?? 'أخرى';
      (groups.get(key) ?? groups.set(key, []).get(key)!).push(s);
    }

    const sectorItems = [...groups].map(([name, list]) => ({
      value: list.reduce((t, s) => t + this.sizeValue(s, by), 0), data: { name, list }
    }));

    return squarify(sectorItems, { x: 0, y: 0, w, h }).map(p => {
      const header = p.h > 44 && p.w > 80 ? HEADER : 0;
      const inner = { x: p.x, y: p.y + header, w: p.w, h: p.h - header };
      const tiles = squarify(p.data.list.map(s => ({ value: this.sizeValue(s, by), data: s })), inner)
        .map(t => ({ s: t.data, x: t.x, y: t.y, w: t.w, h: t.h, color: heatColor(t.data.changePercent) }));

      const wTotal = p.data.list.reduce((t, s) => t + this.sizeValue(s, by), 0);
      const change = wTotal > 0
        ? p.data.list.reduce((t, s) => t + (s.changePercent ?? 0) * this.sizeValue(s, by), 0) / wTotal : null;
      return { name: p.data.name, x: p.x, y: p.y, w: p.w, h: p.h, header, change, tiles };
    });
  });

  constructor() {
    const destroyRef = inject(DestroyRef);
    this.reload();
    const timer = setInterval(() => { if (!document.hidden) this.reload(); }, 60_000);
    destroyRef.onDestroy(() => clearInterval(timer));

    afterNextRender(() => {
      const el = this.host()?.nativeElement;
      if (!el) return;
      this.width.set(Math.floor(el.clientWidth));
      const ro = new ResizeObserver(() => this.width.set(Math.floor(el.clientWidth)));
      ro.observe(el);
      destroyRef.onDestroy(() => ro.disconnect());
    });
  }

  private reload() {
    this.api.stocks().subscribe({
      next: s => { this.stocks.set(s); this.loaded.set(true); },
      error: () => this.loaded.set(true)
    });
  }

  private sizeValue(s: StockListItem, by: SizeBy): number {
    return by === 'cap' ? (s.marketCap ?? 0) : this.valueOf(s);
  }

  protected valueOf(s: StockListItem): number {
    return (s.volume ?? 0) * (s.price ?? 0);
  }

  protected fontFor(t: Tile): number {
    return Math.max(9, Math.min(18, t.w / (t.s.symbol.length * 0.75), t.h / 2.3));
  }

  protected open(symbol: string) { this.router.navigate(['/stock', symbol]); }
}
