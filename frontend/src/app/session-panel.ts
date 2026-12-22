import { DecimalPipe } from '@angular/common';
import { Component, DestroyRef, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CompactPipe } from './compact.pipe';
import { MarketSummary, SessionPhase } from './models';

const LABELS: Record<SessionPhase, string> = {
  Open: 'الجلسة مفتوحة',
  PreOpen: 'قبل الافتتاح',
  Closed: 'الجلسة مقفولة',
  Weekend: 'إجازة نهاية الأسبوع',
  NoTrading: 'لا يوجد تداول اليوم (إجازة رسمية غالبًا)'
};

const pad = (n: number) => String(n).padStart(2, '0');

@Component({
  selector: 'app-session-panel',
  imports: [DecimalPipe, RouterLink, CompactPipe],
  template: `
    @let s = summary();
    <section class="card panel">
      <div class="status">
        <div class="badge" [class]="'p-' + s.session.phase">
          <span class="dot"></span> {{ label() }}
        </div>

        <div class="count">
          @if (remaining() > 0) {
            <small class="muted">{{ s.session.nextEvent === 'close' ? 'تقفل بعد' : 'تفتح بعد' }}</small>
            <b class="num clock">{{ countdown() }}</b>
          } @else {
            <small class="muted">جاري التحديث...</small>
          }
        </div>

        <ul class="info muted">
          <li>مواعيد الجلسة: <b class="num">{{ s.session.openTime }} – {{ s.session.closeTime }}</b> بتوقيت القاهرة</li>
          <li>أيام التداول: الأحد إلى الخميس</li>
          <li>الوقت الآن في القاهرة: <b class="num">{{ cairoNow() }}</b></li>
          @if (s.session.lastTradingDate) { <li>آخر يوم تداول: <span class="num">{{ s.session.lastTradingDate }}</span></li> }
          <li>الأسعار متأخرة 15 دقيقة@if (s.updatedAt) { · آخر تحديث {{ updatedTime() }} }</li>
        </ul>
      </div>

      <div class="indices">
        @for (i of s.indices; track i.symbol) {
          <div class="idx">
            <div class="muted">{{ i.nameAr }}</div>
            <b class="num val">{{ i.price | number:'1.0-2' }}</b>
            <span class="num" [class.up]="i.changePercent >= 0" [class.down]="i.changePercent < 0">
              {{ i.changePercent >= 0 ? '▲' : '▼' }} {{ abs(i.changePercent) | number:'1.2-2' }}%
            </span>
          </div>
        } @empty { <div class="muted">بيانات المؤشرات غير متاحة الآن.</div> }
      </div>

      <div class="breadth">
        <div class="muted">اتساع السوق ({{ s.breadth.total }} سهم)</div>
        <div class="bar" title="صاعد / ثابت / هابط">
          <div class="b-up" [style.flex]="s.breadth.up"></div>
          <div class="b-flat" [style.flex]="s.breadth.flat"></div>
          <div class="b-down" [style.flex]="s.breadth.down"></div>
        </div>
        <div class="legend">
          <span class="up">▲ {{ s.breadth.up }} صاعد</span>
          <span class="muted">● {{ s.breadth.flat }} ثابت</span>
          <span class="down">▼ {{ s.breadth.down }} هابط</span>
        </div>
        <div class="totals">
          <div><span class="muted">قيمة التداول</span><b>{{ s.totals.value | compact }} ج.م</b></div>
          <div><span class="muted">حجم التداول</span><b>{{ s.totals.volume | compact }} سهم</b></div>
          <div><span class="muted">أسهم متداولة</span><b>{{ s.totals.tradedStocks }}</b></div>
        </div>
        <a routerLink="/heatmap" class="hm-link">🗺️ افتح الخريطة الحرارية</a>
      </div>
    </section>
  `,
  styles: `
    .panel { display: grid; grid-template-columns: 1.1fr 1fr 1.1fr; gap: 20px; margin-bottom: 16px; }
    @media (max-width: 1000px) { .panel { grid-template-columns: 1fr; } }
    .badge { display: inline-flex; align-items: center; gap: 8px; padding: 4px 14px; border-radius: 20px;
      background: var(--card-2); font-weight: 700; }
    .dot { width: 10px; height: 10px; border-radius: 50%; background: var(--muted); }
    .p-Open { color: var(--up); } .p-Open .dot { background: var(--up); box-shadow: 0 0 8px var(--up); }
    .p-PreOpen { color: var(--warn); } .p-PreOpen .dot { background: var(--warn); }
    .p-Closed, .p-Weekend, .p-NoTrading { color: var(--muted); }
    .count { margin: 10px 0 6px; display: flex; align-items: baseline; gap: 10px; }
    .clock { font-size: 30px; font-variant-numeric: tabular-nums; }
    .info { list-style: none; margin: 8px 0 0; padding: 0; font-size: 13px; }
    .info li { padding: 1px 0; }
    .indices { display: flex; flex-direction: column; gap: 8px; }
    .idx { display: grid; grid-template-columns: 1fr auto auto; gap: 12px; align-items: baseline;
      background: var(--card-2); border-radius: 8px; padding: 8px 12px; }
    .val { font-size: 18px; }
    .bar { display: flex; height: 12px; border-radius: 6px; overflow: hidden; margin: 8px 0 6px; background: var(--card-2); }
    .b-up { background: var(--up); } .b-flat { background: #4b556d; } .b-down { background: var(--down); }
    .legend { display: flex; justify-content: space-between; font-size: 13px; }
    .totals { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-top: 12px; }
    .totals div { background: var(--card-2); border-radius: 8px; padding: 6px 10px; display: flex; flex-direction: column; font-size: 12px; }
    .totals b { font-size: 14px; }
    .hm-link { display: inline-block; margin-top: 10px; font-size: 14px; }
  `
})
export class SessionPanel {
  readonly summary = input.required<MarketSummary>();

  private now = signal(Date.now());
  private fetchedAt = signal(Date.now());

  constructor() {
    const id = setInterval(() => this.now.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(id));
    // كل ما توصل بيانات جديدة نعيد ضبط ساعة العدّاد على وقت الخادم
    effect(() => { this.summary(); this.fetchedAt.set(Date.now()); });
  }

  protected label = computed(() => LABELS[this.summary().session.phase]);

  /** الوقت الحالي بحسب ساعة الخادم (بيتفادى فرق ساعة الجهاز). */
  private serverNow = computed(() =>
    Date.parse(this.summary().session.nowUtc) + (this.now() - this.fetchedAt()));

  protected remaining = computed(() => Date.parse(this.summary().session.nextEventAtUtc) - this.serverNow());

  protected countdown = computed(() => {
    const total = Math.max(0, Math.floor(this.remaining() / 1000));
    const d = Math.floor(total / 86400);
    const h = Math.floor((total % 86400) / 3600);
    const m = Math.floor((total % 3600) / 60);
    const sec = total % 60;
    return (d > 0 ? `${d} يوم ` : '') + `${pad(h)}:${pad(m)}:${pad(sec)}`;
  });

  protected cairoNow = computed(() =>
    new Date(this.serverNow()).toLocaleTimeString('en-GB', { timeZone: 'Africa/Cairo', hour: '2-digit', minute: '2-digit' }));

  protected updatedTime() {
    const u = this.summary().updatedAt;
    return u ? new Date(u).toLocaleTimeString('en-GB', { timeZone: 'Africa/Cairo', hour: '2-digit', minute: '2-digit' }) : '';
  }

  protected abs = Math.abs;
}
