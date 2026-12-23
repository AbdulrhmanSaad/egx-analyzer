import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { catchError, of } from 'rxjs';
import { Api } from './api';
import { CompactPipe } from './compact.pipe';
import { displayName, sectorAr } from './labels';
import { BudgetCalculator } from './budget-calculator';
import {
  AnalysisDto, CandleDto, Indicators, Level, LevelsResult, NewsItem, PivotSet, StockDetails, TradePlan
} from './models';
import { Owner } from './owner';
import { PriceChart } from './price-chart';
import { Timeframe, toMonthly } from './timeframes';
import { Watchlist } from './watchlist';

const STRENGTH: Record<string, string> = { Weak: 'ضعيف', Medium: 'متوسط', Strong: 'قوي' };

@Component({
  selector: 'app-stock-detail',
  imports: [DecimalPipe, DatePipe, NgTemplateOutlet, RouterLink, CompactPipe, PriceChart, BudgetCalculator],
  template: `
    <a routerLink="/" class="back">← كل الأسهم</a>

    @if (notFound()) {
      <div class="card">السهم غير موجود.</div>
    } @else if (stock(); as s) {
      <header class="head card">
        <div>
          <h1>
            {{ s.symbol }}
            <button class="ghost star" [class.on]="watch.has(s.symbol)" (click)="watch.toggle(s.symbol)">
              {{ watch.has(s.symbol) ? '★ متابَع' : '☆ تابع' }}
            </button>
          </h1>
          <div class="ar-name">{{ nameOf(s) }}</div>
          @if (s.nameAr) { <div class="muted en-name">{{ s.name }}</div> }
          <div class="muted">{{ sectorAr(s.sector) }}@if (s.industry) { · {{ s.industry }} }</div>
          <div class="badges">
            @if (s.egx30) { <span class="tag t30">EGX30</span> }
            @if (s.egx70) { <span class="tag t70">EGX70</span> }
            @if (s.egx100) { <span class="tag t100">EGX100</span> }
            @if (s.sharia) { <span class="tag tsh" title="ضمن مؤشر EGX33 الشرعي (قايمة غير رسمية، راجع موقع البورصة)">☪ متوافق مع الشريعة (EGX33)</span> }
          </div>
        </div>
        <div class="price">
          <div class="big num">{{ s.price | number:'1.2-2' }} <small>ج.م</small></div>
          <div class="num" [class.up]="(s.changePercent ?? 0) >= 0" [class.down]="(s.changePercent ?? 0) < 0">
            {{ s.changePercent | number:'1.2-2' }}%
          </div>
          <div class="muted small">متأخر 15 دقيقة@if (s.quoteUpdatedAt) { · {{ s.quoteUpdatedAt | date:'HH:mm' }} }</div>
        </div>
        <div class="day">
          <div><span class="muted">افتتاح</span> <span class="num">{{ s.open | number:'1.2-2' }}</span></div>
          <div><span class="muted">أعلى</span> <span class="num">{{ s.high | number:'1.2-2' }}</span></div>
          <div><span class="muted">أدنى</span> <span class="num">{{ s.low | number:'1.2-2' }}</span></div>
          <div><span class="muted">حجم</span> {{ s.volume | compact }}</div>
        </div>
      </header>

      <section class="grid2">
        <div class="card">
          <div class="chart-bar">
            <h3>الشارت</h3>
            <div class="ranges">
              <span class="tf">
                <button class="ghost" [class.sel]="timeframe() === 'D'" (click)="setTimeframe('D')">يومي</button>
                <button class="ghost" [class.sel]="timeframe() === 'M'" (click)="setTimeframe('M')">شهري</button>
              </span>
              @for (r of ranges(); track r.key) {
                <button class="ghost" [class.sel]="range() === r.key" (click)="range.set(r.key)">{{ r.label }}</button>
              }
              <label class="chk"><input type="checkbox" [checked]="showMa()" (change)="showMa.set(!showMa())"> المتوسطات</label>
            </div>
          </div>
          @if (candles().length) {
            <app-price-chart [candles]="candles()" [levels]="levels()" [showMa]="showMa()" />
            <div class="legend muted">
              @for (m of maLabels(); track m.label) { <span [style.color]="m.color">━ {{ m.label }}</span> }
              <span class="up">┅ دعم</span> <span class="down">┅ مقاومة</span> <span>(الخط المتصل = قوي)</span>
            </div>
          } @else {
            <p class="muted">جاري تحميل التاريخ... (أول تشغيل بيحتاج بضع دقائق لتحميل 5 سنين لكل الأسهم)</p>
          }
        </div>

        <div class="card">
          <h3>الدعوم والمقاومات</h3>
          @if (levels(); as l) {
            <div class="lv-title down">المقاومات</div>
            @for (x of reversed(l.resistances); track x.price) { <ng-container *ngTemplateOutlet="lvl; context: { $implicit: x }" /> }
            <div class="now">السعر الحالي <b class="num">{{ l.price | number:'1.2-2' }}</b></div>
            <div class="lv-title up">الدعوم</div>
            @for (x of l.supports; track x.price) { <ng-container *ngTemplateOutlet="lvl; context: { $implicit: x }" /> }

            @if (l.dailyPivot; as p) { <ng-container *ngTemplateOutlet="pivot; context: { $implicit: p, title: 'بيفوت يومي' }" /> }
            @if (l.weeklyPivot; as p) { <ng-container *ngTemplateOutlet="pivot; context: { $implicit: p, title: 'بيفوت أسبوعي' }" /> }
          } @else {
            <p class="muted">{{ levelsMsg() }}</p>
          }
        </div>
      </section>

      <section class="card calc-card">
        <h3>🧮 حاسبة الميزانية</h3>
        @if (plan(); as pl) {
          <p class="muted small">الخطة من الدعوم والمقاومات: الهدف الأول <b class="num">{{ pl.target1 | number:'1.2-2' }}</b>،
            الثاني <b class="num">{{ pl.target2 | number:'1.2-2' }}</b>، وقف الخسارة <b class="num">{{ pl.stopLoss | number:'1.2-2' }}</b>
            (عائد/مخاطرة {{ pl.rewardRisk | number:'1.1-1' }}). خطة آلية للاسترشاد مش توصية.</p>
          <app-budget-calculator [price]="pl.price" [target1]="pl.target1" [target2]="pl.target2" [stop]="pl.stopLoss" />
        } @else if (s.price) {
          <p class="muted small">مفيش خطة (التاريخ مش كفاية لحساب الدعوم والمقاومات)، فحاسبة الأسهم بس:</p>
          <app-budget-calculator [price]="s.price" />
        }
      </section>

      <section class="card ai">
        <div class="ai-head">
          <h3>🤖 تحليل الذكاء الاصطناعي</h3>
          @if (owner.canGenerate()) {
            <button (click)="generate()" [disabled]="aiBusy()">
              {{ aiBusy() ? 'جاري التحليل...' : (analysis() ? 'تحديث التحليل' : 'توليد تحليل') }}
            </button>
          }
        </div>

        @if (aiError()) { <div class="errbox">{{ aiError() }}</div> }

        @if (analysis(); as a) {
          <div class="trend">
            الاتجاه العام:
            <b [class.up]="a.analysis.trend === 'صاعد'" [class.down]="a.analysis.trend === 'هابط'">{{ a.analysis.trend }}</b>
            <span class="muted small"> · {{ a.model }} · {{ a.createdAt | date:'yyyy-MM-dd HH:mm' }}</span>
          </div>
          <div class="ai-grid">
            <div><h4>التحليل الفني</h4><p>{{ a.analysis.technicalSummary }}</p></div>
            <div><h4>التحليل المالي</h4><p>{{ a.analysis.fundamentalSummary }}</p></div>
            <div><h4>الأخبار</h4><p>{{ a.analysis.newsSummary }}</p></div>
          </div>
          <h4>السيناريوهات</h4>
          <div class="ai-grid">
            @for (sc of a.analysis.scenarios; track sc.name) {
              <div class="sc">
                <b>{{ sc.name }}</b>
                <p>{{ sc.description }}</p>
                @if (sc.levels?.length) { <div class="muted small">مستويات: <span class="num">{{ sc.levels!.join(' · ') }}</span></div> }
              </div>
            }
          </div>
          @if (a.analysis.risks.length) {
            <h4>المخاطر</h4>
            <ul>@for (r of a.analysis.risks; track r) { <li>{{ r }}</li> }</ul>
          }
          <p class="disc">⚠️ {{ a.disclaimer }}</p>
        } @else if (!aiBusy() && !aiError()) {
          <p class="muted">لسه مفيش تحليل لليوم.{{ owner.canGenerate() ? ' اضغط "توليد تحليل" (بيستخدم مفتاح الـ AI بتاعك وبيتخزن لباقي اليوم).' : '' }}</p>
        }
      </section>

      <section class="grid3">
        <div class="card">
          <h3>المؤشرات الفنية</h3>
          @if (ind(); as i) {
            <table class="kv">
              <tr><td>RSI (14)</td><td class="num">{{ i.rsi14 | number:'1.1-1' }}</td></tr>
              <tr><td>MACD</td><td class="num">{{ i.macd | number:'1.2-2' }} / {{ i.macdSignal | number:'1.2-2' }}</td></tr>
              <tr><td>SMA 20 / 50 / 200</td>
                  <td class="num">{{ fmt(i.sma20) }} / {{ fmt(i.sma50) }} / {{ fmt(i.sma200) }}</td></tr>
              <tr><td>بولينجر (أعلى/أدنى)</td><td class="num">{{ fmt(i.bollingerUpper) }} / {{ fmt(i.bollingerLower) }}</td></tr>
              <tr><td>ATR (14)</td><td class="num">{{ i.atr14 | number:'1.2-2' }}</td></tr>
              <tr><td>متوسط حجم 20 يوم</td><td>{{ i.avgVolume20 | compact }}</td></tr>
            </table>
            <ul class="signals">
              @for (sg of i.signals; track sg.text) {
                <li [class.up]="sg.tone === 'Bullish'" [class.down]="sg.tone === 'Bearish'">{{ sg.text }}</li>
              }
            </ul>
          } @else { <p class="muted">لسه مفيش تاريخ كفاية.</p> }
        </div>

        <div class="card">
          <h3>المؤشرات المالية</h3>
          @if (stock(); as s) {
            <table class="kv">
              <tr><td>مكرر الربحية P/E</td><td class="num">{{ s.priceEarnings === null ? '—' : (s.priceEarnings | number:'1.1-1') }}</td></tr>
              <tr><td>ربحية السهم EPS</td><td class="num">{{ s.eps === null ? '—' : (s.eps | number:'1.2-2') }}</td></tr>
              <tr><td>السعر / القيمة الدفترية</td><td class="num">{{ s.priceBook === null ? '—' : (s.priceBook | number:'1.2-2') }}</td></tr>
              <tr><td>العائد على حقوق الملكية</td><td class="num">{{ s.returnOnEquity === null ? '—' : (s.returnOnEquity | number:'1.1-1') + '%' }}</td></tr>
              <tr><td>الدين / حقوق الملكية</td><td class="num">{{ s.debtToEquity === null ? '—' : (s.debtToEquity | number:'1.2-2') }}</td></tr>
              <tr><td>عائد التوزيعات</td><td class="num">{{ s.dividendYield === null ? '—' : (s.dividendYield | number:'1.2-2') + '%' }}</td></tr>
              <tr><td>الإيرادات (12 شهر)</td><td>{{ s.revenue | compact }}</td></tr>
              <tr><td>صافي الربح (12 شهر)</td><td>{{ s.netIncome | compact }}</td></tr>
              <tr><td>القيمة السوقية</td><td>{{ s.marketCap | compact }}</td></tr>
            </table>
          }
        </div>

        <div class="card">
          <h3>الأخبار</h3>
          @for (n of news(); track n.id) {
            <a class="news" [href]="n.url" target="_blank" rel="noopener noreferrer">
              {{ n.title }}
              <span class="muted small">{{ n.source }} · {{ n.publishedAt | date:'yyyy-MM-dd' }}</span>
            </a>
          } @empty { <p class="muted">لا توجد أخبار حديثة.</p> }
        </div>
      </section>
    } @else {
      <p class="muted">جاري التحميل...</p>
    }

    <ng-template #lvl let-x>
      <div class="lvl">
        <span class="num"><b>{{ x.price | number:'1.2-2' }}</b></span>
        <span class="tag" [class]="'s-' + x.strength">{{ strength(x) }}</span>
        <span class="muted lbl">{{ x.label }}</span>
        <span class="num" [class.up]="x.distancePct >= 0" [class.down]="x.distancePct < 0">{{ x.distancePct | number:'1.1-1' }}%</span>
      </div>
    </ng-template>

    <ng-template #pivot let-p let-title="title">
      <details>
        <summary>{{ title }}</summary>
        <table class="kv">
          @for (row of pivotRows(p); track row[0]) { <tr><td>{{ row[0] }}</td><td class="num">{{ row[1] | number:'1.2-2' }}</td></tr> }
        </table>
      </details>
    </ng-template>
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 12px; }
    .calc-card { margin-bottom: 16px; }
    .badges { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .tag { font-size: 12px; padding: 2px 10px; border-radius: 10px; }
    .t30 { background: rgba(79,140,255,.25); color: #9bbcff; }
    .t70 { background: rgba(245,158,11,.2); color: #fbbf5c; }
    .t100 { background: var(--card-2); color: var(--muted); }
    .tsh { background: rgba(34,197,94,.2); color: #6ee79a; }
    .ar-name { font-size: 18px; font-weight: 600; }
    .en-name { font-size: 13px; direction: ltr; text-align: end; unicode-bidi: plaintext; }
    h1 { margin: 0; display: flex; gap: 12px; align-items: center; }
    .head { display: flex; flex-wrap: wrap; gap: 24px; justify-content: space-between; align-items: center; margin-bottom: 16px; }
    .price { text-align: center; }
    .big { font-size: 34px; font-weight: 700; }
    .big small { font-size: 14px; color: var(--muted); font-weight: 400; }
    .small { font-size: 12px; }
    .day { display: grid; grid-template-columns: repeat(2, auto); gap: 4px 20px; }
    .star.on { color: var(--warn); border-color: var(--warn); }
    .star { padding: 3px 10px; font-size: 13px; }
    .grid2 { display: grid; grid-template-columns: minmax(0, 2fr) minmax(280px, 1fr); gap: 16px; margin-bottom: 16px; }
    .grid3 { display: grid; grid-template-columns: repeat(auto-fit, minmax(300px, 1fr)); gap: 16px; margin-top: 16px; }
    @media (max-width: 900px) { .grid2 { grid-template-columns: 1fr; } }
    .chart-bar { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8px; align-items: center; }
    .chart-bar h3 { margin: 0; }
    .ranges { display: flex; gap: 6px; align-items: center; }
    .ranges .ghost { padding: 3px 12px; }
    .ranges .sel { border-color: var(--accent); color: var(--accent); }
    .tf { display: inline-flex; gap: 4px; padding-inline-end: 10px; margin-inline-end: 4px; border-inline-end: 1px solid var(--border); }
    .tf .sel { background: var(--accent); color: #fff; }
    .chk { display: flex; gap: 4px; align-items: center; margin-inline-start: 8px; }
    .legend { display: flex; flex-wrap: wrap; gap: 14px; font-size: 12px; margin-top: 6px; }
    .lv-title { font-weight: 700; margin: 6px 0; }
    .lvl { display: grid; grid-template-columns: 70px 56px 1fr auto; gap: 8px; align-items: center; padding: 5px 0; border-bottom: 1px solid var(--border); font-size: 13px; }
    .lbl { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .tag { font-size: 11px; padding: 1px 8px; border-radius: 10px; text-align: center; background: var(--card-2); }
    .s-Strong { background: rgba(79,140,255,.25); color: #9bbcff; }
    .s-Medium { background: rgba(245,158,11,.2); color: #fbbf5c; }
    .now { text-align: center; padding: 8px; margin: 8px 0; background: var(--card-2); border-radius: 8px; }
    details { margin-top: 10px; }
    summary { cursor: pointer; color: var(--muted); }
    .ai-head { display: flex; justify-content: space-between; align-items: center; }
    .ai-head h3 { margin: 0; }
    .trend { margin: 12px 0; font-size: 17px; }
    .ai-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 16px; }
    .ai h4 { margin: 12px 0 4px; color: var(--accent); }
    .ai p { margin: 0; }
    .sc { background: var(--card-2); border-radius: 8px; padding: 10px 12px; }
    .errbox { background: rgba(239,68,68,.12); border: 1px solid var(--down); border-radius: 8px; padding: 10px 12px; margin-top: 12px; }
    .disc { margin-top: 14px; color: var(--warn); font-size: 13px; }
    table.kv { width: 100%; border-collapse: collapse; }
    table.kv td { padding: 5px 0; border-bottom: 1px solid var(--border); }
    table.kv td:last-child { text-align: end; }
    .signals { padding-inline-start: 18px; margin: 10px 0 0; }
    .news { display: block; padding: 8px 0; border-bottom: 1px solid var(--border); color: var(--text); text-decoration: none; }
    .news:hover { color: var(--accent); }
    .news span { display: block; }
  `
})
export class StockDetail {
  readonly symbol = input.required<string>();

  private api = inject(Api);
  protected watch = inject(Watchlist);
  protected owner = inject(Owner);

  protected stock = signal<StockDetails | null>(null);
  protected notFound = signal(false);
  protected candlesAll = signal<CandleDto[]>([]);
  protected levels = signal<LevelsResult | null>(null);
  protected levelsMsg = signal('جاري التحميل...');
  protected ind = signal<Indicators | null>(null);
  protected plan = signal<TradePlan | null>(null);
  protected news = signal<NewsItem[]>([]);
  protected analysis = signal<AnalysisDto | null>(null);
  protected aiBusy = signal(false);
  protected aiError = signal('');

  protected timeframe = signal<Timeframe>('D');
  protected range = signal('1y');
  protected showMa = signal(true);

  // عدد الشموع لكل نطاق: يومي = جلسات، شهري = شهور
  private static readonly BARS: Record<Timeframe, Record<string, number>> = {
    D: { '6m': 130, '1y': 260, '2y': 520, '5y': Infinity },
    M: { '2y': 24, '5y': Infinity }
  };

  protected ranges = computed(() => this.timeframe() === 'D'
    ? [{ key: '6m', label: '6 شهور' }, { key: '1y', label: 'سنة' }, { key: '2y', label: 'سنتين' }, { key: '5y', label: '5 سنين' }]
    : [{ key: '2y', label: 'سنتين' }, { key: '5y', label: 'كل التاريخ' }]);

  protected maLabels = computed(() => this.timeframe() === 'D'
    ? [{ label: 'SMA20', color: '#f59e0b' }, { label: 'SMA50', color: '#4f8cff' }, { label: 'SMA200', color: '#c084fc' }]
    : [{ label: 'SMA6', color: '#f59e0b' }, { label: 'SMA12', color: '#4f8cff' }, { label: 'SMA24', color: '#c084fc' }]);

  protected candles = computed(() => {
    const tf = this.timeframe();
    const all = tf === 'M' ? toMonthly(this.candlesAll()) : this.candlesAll();
    const n = StockDetail.BARS[tf][this.range()] ?? Infinity;
    return all.slice(Math.max(0, all.length - n));
  });

  protected setTimeframe(tf: Timeframe) {
    this.timeframe.set(tf);
    this.range.set(tf === 'D' ? '1y' : '5y');
  }

  constructor() {
    effect(() => this.load(this.symbol()));
  }

  private load(symbol: string) {
    this.stock.set(null);
    this.notFound.set(false);
    this.candlesAll.set([]);
    this.levels.set(null);
    this.levelsMsg.set('جاري التحميل...');
    this.ind.set(null);
    this.plan.set(null);
    this.news.set([]);
    this.analysis.set(null);
    this.aiError.set('');

    this.api.stock(symbol).subscribe({
      next: s => this.stock.set(s),
      error: () => this.notFound.set(true)
    });
    this.api.candles(symbol, '5y').pipe(catchError(() => of([]))).subscribe(c => this.candlesAll.set(c));
    this.api.levels(symbol).subscribe({
      next: l => this.levels.set(l),
      error: (e: HttpErrorResponse) => this.levelsMsg.set(e.error?.detail ?? 'تعذّر حساب المستويات.')
    });
    this.api.indicators(symbol).pipe(catchError(() => of(null))).subscribe(i => this.ind.set(i));
    this.api.plan(symbol).pipe(catchError(() => of(null))).subscribe(p => this.plan.set(p));
    this.api.news(symbol).pipe(catchError(() => of([]))).subscribe(n => this.news.set(n));
    this.api.analysis(symbol).pipe(catchError(() => of(null))).subscribe(a => this.analysis.set(a));
  }

  protected generate() {
    this.aiBusy.set(true);
    this.aiError.set('');
    this.api.refreshAnalysis(this.symbol()).subscribe({
      next: a => { this.analysis.set(a); this.aiBusy.set(false); },
      error: (e: HttpErrorResponse) => {
        this.aiError.set(e.error?.detail ?? 'فشل توليد التحليل.');
        this.aiBusy.set(false);
      }
    });
  }

  protected readonly sectorAr = sectorAr;
  protected readonly nameOf = displayName;

  protected reversed(l: Level[]) { return [...l].reverse(); }
  protected strength(l: Level) { return STRENGTH[l.strength]; }
  protected fmt(v: number | null) { return v === null ? '—' : v.toFixed(2); }
  protected pivotRows(p: PivotSet): [string, number][] {
    return [['R3', p.r3], ['R2', p.r2], ['R1', p.r1], ['P', p.p], ['S1', p.s1], ['S2', p.s2], ['S3', p.s3]];
  }
}
