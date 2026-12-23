import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { BudgetCalculator } from './budget-calculator';
import { displayName } from './labels';
import { RecommendationBatch } from './models';
import { Owner } from './owner';

@Component({
  selector: 'app-picks',
  imports: [DecimalPipe, DatePipe, RouterLink, BudgetCalculator],
  template: `
    <a routerLink="/" class="back">← كل الأسهم</a>

    <div class="top">
      <div>
        <h1>🎯 ترشيحات اليوم</h1>
        <p class="muted">
          أسهم بوضع فني صعودي حسب قواعد آلية (اتجاه وزخم وحجم وعائد/مخاطرة). بتتولد تلقائيًا كل يوم الساعة 8 مساءً (أيام التداول) بشرط إن الـ API شغال.
        </p>
        <p class="honest">
          ⚖️ <b>تنبيه مهم:</b> الاختبار التاريخي على 4 سنين ما أثبتش إن الترشيحات دي بتتفوق على متوسط السوق (أداؤها قريب منه).
          فاستخدمها <b>كقايمة للبحث</b> مش كتوقع بالصعود، والتزم بوقف الخسارة والميزانية.
          <a routerLink="/track-record">شوف سجل النتائج والاختبار التاريخي ←</a>
        </p>
      </div>
      <div class="top-actions">
        <a routerLink="/track-record" class="btn-link">📊 سجل النتائج</a>
        @if (owner.canGenerate()) {
          <button (click)="generate()" [disabled]="busy()">{{ busy() ? 'جاري الفحص...' : 'توليد الآن' }}</button>
        }
      </div>
    </div>

    @if (error()) { <div class="errbox">{{ error() }}</div> }

    @if (batch(); as b) {
      <p class="muted meta">
        ترشيحات يوم {{ b.date }} · اتولّدت {{ b.createdAt | date:'yyyy-MM-dd HH:mm' }}
        @if (b.model) { · شرح بواسطة {{ b.model }} }
        · الدفعة القادمة {{ b.nextRunAt }} (بتوقيت القاهرة)
      </p>

      @for (p of b.picks; track p.symbol) {
        <article class="card pick">
          <div class="head">
            <div class="rank">{{ p.rank }}</div>
            <div class="id">
              <a [routerLink]="['/stock', p.symbol]"><b>{{ p.symbol }}</b></a>
              <div class="muted name" [title]="p.name">{{ nameOf(p) }}@if (p.sharia) { <span class="sh" title="ضمن مؤشر EGX33 الشرعي (قايمة غير رسمية)"> · ☪ متوافق مع الشريعة</span> }</div>
            </div>
            <div class="score" title="درجة الترشيح من 100">
              <div class="bar"><div [style.width.%]="p.score"></div></div>
              <small class="muted">الدرجة {{ p.score | number:'1.0-0' }}/100</small>
            </div>
          </div>

          <div class="plan">
            <div><span class="muted">السعر</span><b class="num">{{ p.price | number:'1.2-2' }}</b></div>
            <div><span class="muted">الهدف الأول</span><b class="num up">{{ p.target1 | number:'1.2-2' }} (+{{ p.upsidePct }}%)</b></div>
            <div><span class="muted">الهدف الثاني</span><b class="num up">{{ p.target2 | number:'1.2-2' }}</b></div>
            <div><span class="muted">وقف الخسارة</span><b class="num down">{{ p.stopLoss | number:'1.2-2' }}</b></div>
            <div><span class="muted">عائد/مخاطرة</span><b class="num">{{ p.rewardRisk | number:'1.1-1' }}</b></div>
          </div>

          @if (p.summary) { <p class="summary">{{ p.summary }}</p> }

          <details class="calc">
            <summary>🧮 حاسبة الميزانية</summary>
            <app-budget-calculator [price]="p.price" [target1]="p.target1" [target2]="p.target2" [stop]="p.stopLoss" />
          </details>

          <details>
            <summary>أسباب الترشيح ({{ p.reasons.length }})</summary>
            <ul>@for (r of p.reasons; track r) { <li>{{ r }}</li> }</ul>
          </details>
        </article>
      } @empty {
        <div class="card muted">مفيش أسهم تحقق شروط الترشيح النهارده، وده طبيعي في السوق الضعيف.</div>
      }

      <p class="disc">⚠️ {{ b.disclaimer }}</p>
    } @else if (!busy() && !error()) {
      <div class="card muted">لسه مفيش ترشيحات. هتتولد تلقائيًا الساعة 8 مساءً{{ owner.canGenerate() ? '، أو اضغط "توليد الآن"' : '' }}.</div>
    }
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 12px; }
    .top { display: flex; justify-content: space-between; gap: 16px; align-items: flex-start; flex-wrap: wrap; }
    h1 { margin: 0 0 4px; }
    .top p { margin: 0; max-width: 640px; }
    .honest { margin: 8px 0 0; padding: 8px 12px; max-width: 640px; border-radius: 8px; font-size: 14px;
      background: rgba(245,158,11,.1); border: 1px solid rgba(245,158,11,.35); color: #fbbf5c; }
    .meta { margin: 12px 0; }
    .top-actions { display: flex; gap: 10px; align-items: center; }
    .btn-link { padding: 7px 14px; border: 1px solid var(--border); border-radius: 8px; color: var(--text); text-decoration: none; }
    .pick { margin-bottom: 14px; }
    .head { display: flex; align-items: center; gap: 14px; }
    .rank { width: 36px; height: 36px; border-radius: 50%; background: var(--accent); display: grid; place-items: center; font-weight: 700; }
    .id { flex: 1; font-size: 18px; }
    .name { font-size: 13px; unicode-bidi: plaintext; }
    .sh { color: #6ee79a; }
    .score { width: 150px; text-align: center; }
    .bar { height: 8px; background: var(--card-2); border-radius: 4px; overflow: hidden; margin-bottom: 4px; }
    .bar div { height: 100%; background: var(--up); }
    .plan { display: grid; grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); gap: 10px; margin: 14px 0; }
    .plan div { background: var(--card-2); border-radius: 8px; padding: 8px 12px; display: flex; flex-direction: column; }
    .summary { margin: 0 0 10px; }
    details summary { cursor: pointer; color: var(--muted); }
    .calc { margin-bottom: 8px; }
    .calc > :not(summary) { margin-top: 10px; }
    ul { margin: 8px 0 0; padding-inline-start: 20px; }
    .errbox { background: rgba(239,68,68,.12); border: 1px solid var(--down); border-radius: 8px; padding: 10px 12px; margin: 12px 0; }
    .disc { color: var(--warn); font-size: 13px; margin-top: 16px; }
  `
})
export class Picks {
  private api = inject(Api);
  protected owner = inject(Owner);

  protected readonly nameOf = displayName;
  protected batch = signal<RecommendationBatch | null>(null);
  protected busy = signal(false);
  protected error = signal('');

  constructor() {
    this.api.recommendations().subscribe({
      next: b => this.batch.set(b),
      error: () => this.error.set('تعذّر الاتصال بالخادم.')
    });
  }

  protected generate() {
    this.busy.set(true);
    this.error.set('');
    this.api.refreshRecommendations().subscribe({
      next: b => { this.batch.set(b); this.busy.set(false); },
      error: (e: HttpErrorResponse) => {
        this.error.set(e.error?.detail ?? 'فشل توليد الترشيحات.');
        this.busy.set(false);
      }
    });
  }
}
