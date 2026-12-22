import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { displayName } from './labels';
import { BacktestResult, OutcomeKind, OutcomeStats, TrackRecord } from './models';

const OUTCOME: Record<OutcomeKind, { label: string; cls: string }> = {
  Target1: { label: 'وصل الهدف', cls: 'win' },
  Stop: { label: 'ضرب الوقف', cls: 'loss' },
  Expired: { label: 'انتهت المدة', cls: 'exp' },
  Open: { label: 'مفتوح', cls: 'open' }
};

@Component({
  selector: 'app-track-record',
  imports: [DecimalPipe, NgTemplateOutlet, FormsModule, RouterLink],
  template: `
    <a routerLink="/picks" class="back">← ترشيحات اليوم</a>
    <h1>📊 سجل نتائج الترشيحات</h1>
    <p class="muted intro">
      بنسأل سؤال واحد: لو كنت مشيت على الترشيحات، إيه اللي حصل بعدها فعلًا؟ كل ترشيح بيتتابع لحد
      <b>{{ horizon() }} جلسات</b>: لو وصل الهدف الأول قبل وقف الخسارة يتحسب نجاح، ولو ضرب الوقف أول يتحسب خسارة،
      ولو اليوم فيه الاتنين بنفترض الوقف الأول (تقدير متحفظ).
    </p>

    <div class="controls">
      <div class="tabs" role="tablist">
        <button class="ghost" [class.sel]="tab() === 'live'" (click)="tab.set('live')">الترشيحات الفعلية</button>
        <button class="ghost" [class.sel]="tab() === 'bt'" (click)="tab.set('bt')">اختبار تاريخي (محاكاة)</button>
      </div>
      <label>مدة المتابعة:
        <select [ngModel]="horizon()" (ngModelChange)="setHorizon(+$event)">
          <option [ngValue]="5">5 جلسات</option><option [ngValue]="10">10 جلسات</option><option [ngValue]="20">20 جلسة</option>
        </select>
      </label>
    </div>

    @if (tab() === 'live') {
      @if (live(); as t) {
        @if (t.stats.picks === 0) {
          <div class="card muted">لسه مفيش ترشيحات محفوظة. الترشيحات بتتحفظ كل يوم الساعة 8 مساءً (أو بزرار "توليد الآن")، وبعد كام جلسة هتبدأ تظهر نتايجها هنا.</div>
        } @else {
          <ng-container *ngTemplateOutlet="statsTpl; context: { $implicit: t.stats }" />
          @if (t.stats.closed < 30) {
            <p class="warn">⚠️ العينة صغيرة ({{ t.stats.closed }} ترشيح مقفول). النسب دي مش دليل على جودة القواعد. جرّب "الاختبار التاريخي" للحصول على عينة أكبر.</p>
          }
          <div class="card scroll">
            <table>
              <thead><tr>
                <th>التاريخ</th><th>السهم</th><th>السعر</th><th>الهدف / الوقف</th><th>النتيجة</th>
                <th>الأيام</th><th>العائد</th><th>أعلى / أدنى</th>
              </tr></thead>
              <tbody>
                @for (p of t.picks; track p.date + p.symbol) {
                  <tr>
                    <td class="num">{{ p.date }}</td>
                    <td><a [routerLink]="['/stock', p.symbol]"><b>{{ p.symbol }}</b></a>
                      <div class="muted nm">{{ nameOf(p) }}</div></td>
                    <td class="num">{{ p.price | number:'1.2-2' }}</td>
                    <td class="num">{{ p.target1 | number:'1.2-2' }} / <span class="down">{{ p.stopLoss | number:'1.2-2' }}</span></td>
                    <td><span class="badge" [class]="outcome(p.outcome).cls">{{ outcome(p.outcome).label }}</span>
                      @if (p.reachedTarget2) { <small class="up"> +هدف 2</small> }</td>
                    <td class="num">{{ p.days }}</td>
                    <td class="num" [class.up]="p.returnPct > 0" [class.down]="p.returnPct < 0">
                      {{ p.returnPct > 0 ? '+' : '' }}{{ p.returnPct | number:'1.1-1' }}%@if (p.outcome === 'Open') { <small class="muted"> (غير محقق)</small> }
                    </td>
                    <td class="num muted">+{{ p.maxGainPct | number:'1.1-1' }}% / {{ p.maxDrawdownPct | number:'1.1-1' }}%</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      } @else if (liveError()) { <div class="errbox">{{ liveError() }}</div> }
      @else { <p class="muted">جاري التحميل...</p> }
    }

    @if (tab() === 'bt') {
      <div class="card">
        <p class="muted">
          بيعيد تشغيل نفس قواعد الترشيح على آخر سنة تقريبًا (يوم كل أسبوع)، وفي كل يوم بيستخدم بيانات لحد اليوم ده بس،
          وبعدين بيشوف اللي حصل فعلًا بعده. بياخد حوالي 10 ثواني.
        </p>
        <button (click)="runBacktest(false)" [disabled]="btBusy()">{{ btBusy() ? 'جاري الاختبار...' : (bt() ? 'إعادة عرض' : 'شغّل الاختبار التاريخي') }}</button>
        @if (bt()) { <button class="ghost" (click)="runBacktest(true)" [disabled]="btBusy()">إعادة حساب</button> }
        @if (btError()) { <div class="errbox">{{ btError() }}</div> }
      </div>

      @if (bt(); as b) {
        @if (b.stats.picks === 0) {
          <div class="card muted">التاريخ المتاح مش كفاية لتشغيل الاختبار.</div>
        } @else {
          <p class="muted meta">{{ b.dates }} يوم اختبار من {{ b.from }} إلى {{ b.to }} · {{ b.stats.picks }} ترشيح · مدة المتابعة {{ b.horizon }} جلسات · اتحسب في {{ b.elapsedSeconds }} ثانية</p>
          <ng-container *ngTemplateOutlet="statsTpl; context: { $implicit: b.stats }" />

          <div class="card cmp">
            <h3>هل الترشيحات أحسن من السوق؟</h3>
            <div class="cmp-grid">
              <div><span class="muted">عائد الترشيحات (احتفاظ {{ b.horizon }} جلسات)</span>
                <b class="num" [class.up]="b.picksHoldReturnPct > 0" [class.down]="b.picksHoldReturnPct < 0">{{ b.picksHoldReturnPct | number:'1.2-2' }}%</b></div>
              <div><span class="muted">متوسط كل الأسهم المفحوصة</span>
                <b class="num" [class.up]="b.universeHoldReturnPct > 0" [class.down]="b.universeHoldReturnPct < 0">{{ b.universeHoldReturnPct | number:'1.2-2' }}%</b></div>
              <div><span class="muted">ترشيحات تفوقت على متوسط السوق</span><b class="num">{{ b.winVsUniversePct | number:'1.0-0' }}%</b></div>
            </div>
            <p class="verdict" [class.good]="beatsMarket()" [class.bad]="!beatsMarket()">{{ verdict() }}</p>
          </div>

          <div class="card caveats">
            <h3>قبل ما تعتمد على النتايج دي</h3>
            <ul>
              <li>الأداء السابق مش ضمان للمستقبل. وفترة سوق صاعد بتزوّق نتايج أي استراتيجية.</li>
              <li>المحاكاة بدون العوامل المالية (مكرر الربحية وغيره) لأن بياناتها التاريخية مش متاحة، فدرجات الترشيح فيها أقل شوية من الفعلية.</li>
              <li>الأسهم المفحوصة هي المدرجة حاليًا فقط (تحيّز البقاء)، وبتتجاهل اللي اتشطب أو اتوقف.</li>
              <li>مفيش عمولات ولا انزلاق سعري. الأسهم الصغيرة ممكن ما تتنفذش على الأسعار دي فعلًا.</li>
              <li>الترشيحات في أيام متقاربة بتتداخل مدتها، فالعينة أقل استقلالية من عددها.</li>
            </ul>
          </div>

          <div class="card scroll">
            <h3>آخر الترشيحات المحاكاة</h3>
            <table>
              <thead><tr><th>التاريخ</th><th>السهم</th><th>السعر</th><th>النتيجة</th><th>الأيام</th><th>عائد الخطة</th><th>عائد الاحتفاظ</th></tr></thead>
              <tbody>
                @for (p of b.recent; track p.date + p.symbol) {
                  <tr>
                    <td class="num">{{ p.date }}</td>
                    <td><a [routerLink]="['/stock', p.symbol]"><b>{{ p.symbol }}</b></a></td>
                    <td class="num">{{ p.price | number:'1.2-2' }}</td>
                    <td><span class="badge" [class]="outcome(p.outcome).cls">{{ outcome(p.outcome).label }}</span></td>
                    <td class="num">{{ p.days }}</td>
                    <td class="num" [class.up]="p.returnPct > 0" [class.down]="p.returnPct < 0">{{ p.returnPct | number:'1.1-1' }}%</td>
                    <td class="num" [class.up]="p.holdReturnPct > 0" [class.down]="p.holdReturnPct < 0">{{ p.holdReturnPct | number:'1.1-1' }}%</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }
    }

    <ng-template #statsTpl let-s>
      <section class="stats">
        <div class="card"><span class="muted">عدد الترشيحات</span><b class="num">{{ s.picks }}</b>
          <small class="muted">{{ s.closed }} مقفول · {{ s.open }} مفتوح</small></div>
        <div class="card"><span class="muted">وصلت الهدف الأول</span><b class="num up">{{ s.winRatePct | number:'1.0-0' }}%</b>
          <small class="muted">{{ s.target1 }} ترشيح</small></div>
        <div class="card"><span class="muted">ضربت وقف الخسارة</span><b class="num down">{{ s.stopRatePct | number:'1.0-0' }}%</b>
          <small class="muted">{{ s.stops }} ترشيح</small></div>
        <div class="card"><span class="muted">انتهت المدة بدون هدف أو وقف</span><b class="num">{{ s.expired }}</b></div>
        <div class="card"><span class="muted">متوسط عائد الخطة</span>
          <b class="num" [class.up]="s.avgReturnPct > 0" [class.down]="s.avgReturnPct < 0">{{ s.avgReturnPct | number:'1.2-2' }}%</b>
          <small class="muted">ربح متوسط {{ s.avgWinPct | number:'1.1-1' }}% · خسارة {{ s.avgLossPct | number:'1.1-1' }}%</small></div>
        <div class="card"><span class="muted">متوسط أيام الخروج</span><b class="num">{{ s.avgDays | number:'1.1-1' }}</b>
          <small class="muted">وصل الهدف الثاني: {{ s.target2Pct | number:'1.0-0' }}%</small></div>
      </section>
    </ng-template>
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 8px; }
    h1 { margin: 0 0 4px; }
    .intro { max-width: 820px; margin: 0 0 14px; }
    .controls { display: flex; flex-wrap: wrap; gap: 16px; align-items: center; margin-bottom: 14px; }
    .tabs { display: inline-flex; gap: 6px; }
    .tabs .ghost, button.ghost { padding: 5px 14px; }
    .tabs .sel { background: var(--accent); border-color: var(--accent); color: #fff; }
    .stats { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 12px; margin-bottom: 14px; }
    .stats .card { display: flex; flex-direction: column; gap: 2px; padding: 12px 14px; }
    .stats b { font-size: 24px; }
    .meta { font-size: 13px; }
    .scroll { overflow-x: auto; margin-bottom: 14px; }
    table { width: 100%; border-collapse: collapse; }
    th, td { padding: 8px 10px; text-align: start; border-bottom: 1px solid var(--border); white-space: nowrap; }
    th { color: var(--muted); font-weight: 600; }
    .nm { font-size: 12px; max-width: 200px; overflow: hidden; text-overflow: ellipsis; unicode-bidi: plaintext; }
    .badge { padding: 2px 10px; border-radius: 10px; font-size: 12px; }
    .badge.win { background: rgba(34,197,94,.2); color: #6ee79a; }
    .badge.loss { background: rgba(239,68,68,.2); color: #ff8a8a; }
    .badge.exp { background: var(--card-2); color: var(--muted); }
    .badge.open { background: rgba(79,140,255,.2); color: #9bbcff; }
    .warn { color: var(--warn); font-size: 13px; }
    .errbox { background: rgba(239,68,68,.12); border: 1px solid var(--down); border-radius: 8px; padding: 10px 12px; margin-top: 12px; }
    .cmp { margin-bottom: 14px; }
    .cmp-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
    .cmp-grid div { background: var(--card-2); border-radius: 8px; padding: 10px 14px; display: flex; flex-direction: column; }
    .cmp-grid b { font-size: 22px; }
    .verdict { margin: 12px 0 0; padding: 10px 14px; border-radius: 8px; font-weight: 600; }
    .verdict.good { background: rgba(34,197,94,.12); color: #6ee79a; }
    .verdict.bad { background: rgba(245,158,11,.12); color: #fbbf5c; }
    .caveats { margin-bottom: 14px; }
    .caveats ul { margin: 0; padding-inline-start: 20px; }
    .caveats li { padding: 2px 0; }
    button + button { margin-inline-start: 8px; }
  `
})
export class TrackRecordPage {
  private api = inject(Api);

  protected readonly nameOf = displayName;
  protected tab = signal<'live' | 'bt'>('live');
  protected horizon = signal(10);

  protected live = signal<TrackRecord | null>(null);
  protected liveError = signal('');
  protected bt = signal<BacktestResult | null>(null);
  protected btBusy = signal(false);
  protected btError = signal('');

  constructor() { this.loadLive(); }

  protected outcome(k: OutcomeKind) { return OUTCOME[k]; }

  protected setHorizon(h: number) {
    this.horizon.set(h);
    this.live.set(null);
    this.bt.set(null);       // نتيجة الاختبار القديمة كانت لمدة تانية
    this.loadLive();
  }

  private loadLive() {
    this.liveError.set('');
    this.api.trackRecord(this.horizon()).subscribe({
      next: t => this.live.set(t),
      error: () => this.liveError.set('تعذّر تحميل سجل النتائج.')
    });
  }

  protected runBacktest(refresh: boolean) {
    this.btBusy.set(true);
    this.btError.set('');
    this.api.backtest(this.horizon(), refresh).subscribe({
      next: b => { this.bt.set(b); this.btBusy.set(false); },
      error: (e: HttpErrorResponse) => {
        this.btError.set(e.error?.detail ?? 'فشل الاختبار التاريخي.');
        this.btBusy.set(false);
      }
    });
  }

  protected beatsMarket = computed(() => {
    const b = this.bt();
    return !!b && b.picksHoldReturnPct > b.universeHoldReturnPct;
  });

  protected verdict = computed(() => {
    const b = this.bt();
    if (!b) return '';
    const diff = Math.round((b.picksHoldReturnPct - b.universeHoldReturnPct) * 100) / 100;
    return diff > 0
      ? `في الفترة دي الترشيحات تفوقت على متوسط السوق بفارق ${diff}% لكل ${b.horizon} جلسات. ده مش ضمان إنها تتكرر.`
      : `في الفترة دي الترشيحات ماتفوقتش على متوسط السوق (الفارق ${diff}% لكل ${b.horizon} جلسات). يعني اختيار سهم عشوائي كان في المتوسط أحسن، فخد الترشيحات كنقطة بداية للبحث مش كإشارة موثوقة.`;
  });
}
