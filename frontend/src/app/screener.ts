import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { displayName, sectorAr } from './labels';
import { ScreenerReport, ScreenerRow, StepStatus } from './models';

/** بنفس ترتيب steps اللي راجعة من الـ API. */
const STEPS = [
  { label: 'فوق متوسط 200', rule: 'الاتجاه الكبير: السعر فوق متوسط 200 يوم' },
  { label: 'فوق متوسط 100', rule: 'الاتجاه المتوسط: السعر فوق متوسط 100 يوم' },
  { label: 'فوق متوسط 50', rule: 'الاتجاه القريب: السعر فوق متوسط 50 يوم' },
  { label: 'قريب من متوسط 20', rule: 'ما تشتريش في العالي: السعر في حدود ±3% من متوسط 20 يوم' },
  { label: 'سيولة 2 مليون+', rule: 'متوسط التداول 2 مليون جنيه في اليوم على الأقل' },
  { label: 'أرباحه زادت', rule: 'الربح من أول السنة المالية أعلى من نفس الفترة السنة اللي فاتت، والقوايم مش متأخرة' },
  { label: 'الكبار شاريين', rule: 'صافي الصفقات الكبيرة في آخر أسبوعين شراء' },
  { label: 'إفصاحات نضيفة', rule: 'مفيش إنذار أو غرامة أو قضية أو زيادة رأس مال أو اندماج في آخر 30 يوم' }
];

const ICONS: Record<StepStatus, string> = { Pass: '✅', Fail: '❌', Unknown: '❔' };

@Component({
  selector: 'app-screener',
  imports: [DatePipe, DecimalPipe, RouterLink],
  template: `
    <h1>🔎 فلتر الـ 8 خطوات</h1>
    <p class="muted intro">كل أسهم البورصة بالجنيه بتعدّي على 8 خطوات. دوس على أي خطوة عشان تشيلها من الفلتر أو ترجّعها.</p>

    @if (error()) { <div class="errbox">{{ error() }}</div> }

    @if (report(); as r) {
      @if (r.unavailableSources.length) {
        <div class="errbox">مصادر مش متاحة دلوقتي: {{ r.unavailableSources.join('، ') }}. الخطوات بتاعتها ظاهرة ❔ ومش محسوبة نجاح.</div>
      }

      <section class="card funnel">
        <div class="bar-row all">
          <span class="lbl">كل الأسهم</span>
          <span class="track"><span class="fill" style="width: 100%"></span></span>
          <b class="num">{{ r.stocks.length }}</b>
        </div>
        @for (s of funnel(); track s.index) {
          <button type="button" class="bar-row" [class.off]="!s.enabled" [attr.aria-pressed]="s.enabled" [title]="s.rule" (click)="toggle(s.index)">
            <span class="lbl">{{ s.enabled ? '☑' : '☐' }} {{ s.index + 1 }}. {{ s.label }}</span>
            <span class="track"><span class="fill" [style.width.%]="s.enabled ? 100 * s.count / r.stocks.length : 0"></span></span>
            <b class="num">{{ s.enabled ? s.count : '—' }}</b>
          </button>
        }
        <p class="muted note">
          اتحسب {{ r.generatedAt | date:'yyyy-MM-dd HH:mm' }} ·
          @if (r.bigTradeSessions) { صفقات الكبار: {{ r.bigTradeSessions }} جلسات متاحة ({{ r.bigTradesFrom }} ← {{ r.bigTradesTo }}) }
          @else { صفقات الكبار: مفيش جلسات متاحة }
        </p>
      </section>

      <h2>✅ عدّت كل الخطوات ({{ passed().length }})</h2>
      @for (s of passed(); track s.symbol) {
        <article class="card stock">
          <div class="head">
            <div>
              <a [routerLink]="['/stock', s.symbol]"><b>{{ s.symbol }}</b></a> · {{ nameOf(s) }}
              @if (s.sharia) { <span class="sh" title="ضمن مؤشر EGX33 الشرعي (قايمة غير رسمية)">☪</span> }
              <div class="muted small">{{ sectorOf(s.sector) }}</div>
            </div>
            <b class="num price">{{ s.price | number:'1.2-3' }}</b>
          </div>
          <ul class="steps">
            @for (st of s.steps; track $index) {
              <li [class.off]="!enabled()[$index]"><span>{{ icons[st.status] }}</span><b>{{ steps[$index].label }}</b><span class="muted">{{ st.detail }}</span></li>
            }
          </ul>
          <div class="plan">
            <div><span class="muted">1️⃣ نص المبلغ الأول</span><b>حوالي <span class="num">{{ s.price | number:'1.2-3' }}</span></b></div>
            <div><span class="muted">2️⃣ النص التاني: بعد إقفال فوق</span><b class="num up">{{ s.plan.confirmLevel === null ? '—' : (s.plan.confirmLevel | number:'1.2-3') }}</b><small class="muted">أعلى سعر في 20 جلسة</small></div>
            <div><span class="muted">🛡️ خروج: إقفال تحت متوسط 50</span><b class="num down">{{ s.plan.sma50 === null ? '—' : (s.plan.sma50 | number:'1.2-3') }}</b></div>
            <div><span class="muted">🛡️ أو تحت آخر قاع</span><b class="num down">{{ s.plan.lastLow === null ? '—' : (s.plan.lastLow | number:'1.2-3') }}</b><small class="muted">أقل سعر في 20 جلسة</small></div>
          </div>
        </article>
      } @empty {
        <div class="card muted">مفيش ولا سهم عدّى كل الخطوات المفعّلة دلوقتي.</div>
      }

      @if (review().length) {
        <h2>❔ محتاجة مراجعة منك ({{ review().length }})</h2>
        <p class="muted">ما سقطتش في أي خطوة، بس فيه خطوة بياناتها مش متاحة.</p>
        <div class="card list">
          @for (s of review(); track s.symbol) {
            <div class="line">
              <a [routerLink]="['/stock', s.symbol]"><b>{{ s.symbol }}</b></a> {{ nameOf(s) }}
              @for (m of missing(s, 'Unknown'); track m.label) { <div class="muted small">❔ {{ m.label }}: {{ m.detail }}</div> }
            </div>
          }
        </div>
      }

      @if (near().length) {
        <h2>🟡 سقطت في خطوة واحدة بس ({{ near().length }})</h2>
        <div class="card list">
          @for (s of near(); track s.symbol) {
            <div class="line">
              <a [routerLink]="['/stock', s.symbol]"><b>{{ s.symbol }}</b></a> {{ nameOf(s) }}
              @for (m of missing(s, 'Fail'); track m.label) { <div class="muted small">❌ {{ m.label }}: {{ m.detail }}</div> }
            </div>
          }
        </div>
      }

      <p class="disc">
        ⚠️ دي طريقة تعليمية مش توصية ولا ضمان. الإفصاحات بتتفحص بكلمات مفتاحية وممكن يفوتها خبر، فراجع إفصاحات الشركة على
        <a href="https://www.egx.com.eg/ar/homepage.aspx" target="_blank" rel="noopener">موقع البورصة</a> قبل أي قرار.
        المصادر (غير رسمية): TradingView للمتوسطات والأرباح، و<a href="https://raylcharts.com" target="_blank" rel="noopener">RAYL</a> لصفقات الكبار والإفصاحات.
      </p>
    } @else if (!error()) {
      <div class="card muted">جاري فحص كل الأسهم...</div>
    }
  `,
  styles: `
    h1 { margin: 0 0 4px; }
    h2 { font-size: 18px; margin: 24px 0 10px; }
    .intro { margin: 0 0 14px; }
    .bar-row { display: grid; grid-template-columns: 190px 1fr 44px; gap: 12px; align-items: center; width: 100%;
      background: none; color: var(--text); padding: 5px 8px; text-align: start; border-radius: 6px; }
    button.bar-row:hover { background: var(--card-2); }
    .bar-row.off { opacity: .45; }
    .track { height: 14px; background: var(--card-2); border-radius: 7px; overflow: hidden; display: block; }
    .fill { display: block; height: 100%; background: var(--up); border-radius: 7px; transition: width .25s; }
    .all .fill { background: var(--accent); }
    .note { margin: 10px 8px 0; font-size: 13px; }
    .small { font-size: 13px; }
    .stock { margin-bottom: 14px; }
    .head { display: flex; justify-content: space-between; gap: 12px; font-size: 17px; }
    .price { font-size: 20px; }
    .sh { color: #6ee79a; }
    .steps { list-style: none; margin: 12px 0; padding: 0; display: grid; gap: 4px; font-size: 14px; }
    .steps li { display: grid; grid-template-columns: 22px 150px 1fr; gap: 8px; }
    .steps li.off { opacity: .45; }
    .plan { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 10px; }
    .plan div { background: var(--card-2); border-radius: 8px; padding: 8px 12px; display: flex; flex-direction: column; align-items: flex-start; }
    .line { padding: 8px 0; border-bottom: 1px solid var(--border); overflow-wrap: anywhere; }
    .line:last-child { border-bottom: 0; }
    .errbox { background: rgba(239,68,68,.12); border: 1px solid var(--down); border-radius: 8px; padding: 10px 12px; margin: 12px 0; }
    .disc { color: var(--warn); font-size: 13px; margin-top: 20px; }
    @media (max-width: 600px) {
      .bar-row { grid-template-columns: 150px 1fr 34px; gap: 8px; font-size: 13px; }
      .steps li { grid-template-columns: 22px 1fr; }
      .steps li .muted { grid-column: 2; }
    }
  `
})
export class ScreenerPage {
  protected readonly steps = STEPS;
  protected readonly icons = ICONS;
  protected readonly nameOf = displayName;
  protected readonly sectorOf = sectorAr;

  protected report = signal<ScreenerReport | null>(null);
  protected error = signal('');
  protected enabled = signal(STEPS.map(() => true));

  /** عدد الأسهم الباقية بعد كل خطوة مفعّلة بالترتيب. */
  protected funnel = computed(() => {
    let left = this.report()?.stocks ?? [];
    return STEPS.map((s, index) => {
      const enabled = this.enabled()[index];
      if (enabled) left = left.filter(x => x.steps[index].status === 'Pass');
      return { ...s, index, enabled, count: left.length };
    });
  });

  protected passed = computed(() => this.select((fails, unknowns) => fails === 0 && unknowns === 0));
  protected review = computed(() => this.select((fails, unknowns) => fails === 0 && unknowns > 0));
  protected near = computed(() => this.select((fails, unknowns) => fails === 1 && unknowns === 0));

  constructor() {
    inject(Api).screener().subscribe({
      next: r => this.report.set(r),
      error: (e: HttpErrorResponse) => this.error.set(e.error?.detail ?? 'تعذّر الاتصال بالخادم.')
    });
  }

  protected toggle(index: number) {
    this.enabled.update(e => e.map((on, i) => (i === index ? !on : on)));
  }

  protected missing(s: ScreenerRow, status: StepStatus) {
    return s.steps
      .map((st, i) => ({ ...st, label: STEPS[i].label, on: this.enabled()[i] }))
      .filter(st => st.on && st.status === status);
  }

  private select(match: (fails: number, unknowns: number) => boolean): ScreenerRow[] {
    return (this.report()?.stocks ?? []).filter(s =>
      match(this.missing(s, 'Fail').length, this.missing(s, 'Unknown').length));
  }
}
