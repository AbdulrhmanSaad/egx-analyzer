import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { BudgetState, sizePosition } from './budget';

const PRESETS = [500, 1_000, 5_000, 10_000, 25_000, 50_000];

/** حاسبة الميزانية: عدد الأسهم المناسبة وربح/خسارة عند الهدفين ووقف الخسارة. */
@Component({
  selector: 'app-budget-calculator',
  imports: [DecimalPipe],
  template: `
    <div class="bc">
      <div class="row">
        <span class="muted">الميزانية (ج.م):</span>
        @for (p of presets; track p) {
          <button type="button" class="ghost chip" [class.sel]="state.budget() === p" (click)="state.budget.set(p)">
            {{ p >= 1000 ? (p / 1000) + 'k' : p }}
          </button>
        }
        <input class="amount num" type="number" min="0" step="100" [value]="state.budget()"
               (input)="setBudget($any($event.target).value)" aria-label="الميزانية بالجنيه">
        <label class="fee" title="اكتب نسبة عمولة شركة السمسرة بتاعتك (للشراء وللبيع). الافتراضي 0.">
          <span class="muted">عمولة %</span>
          <input class="num" type="number" min="0" max="5" step="0.05" [value]="state.commission()"
                 (input)="setFee($any($event.target).value)" aria-label="نسبة العمولة">
        </label>
      </div>

      @if (r().shares > 0) {
        <div class="grid">
          <div><span class="muted">عدد الأسهم</span><b class="num">{{ r().shares | number:'1.0-0' }}</b></div>
          <div><span class="muted">التكلفة</span><b class="num">{{ r().cost | number:'1.0-0' }} ج</b></div>
          <div><span class="muted">المتبقي</span><b class="num">{{ r().leftover | number:'1.0-0' }} ج</b></div>
          @if (target1(); as t) {
            <div class="win"><span class="muted">عند الهدف الأول</span>
              <b class="num up">+{{ pnl(t).pnl | number:'1.0-0' }} ج ({{ pnl(t).pct | number:'1.1-1' }}%)</b></div>
          }
          @if (target2(); as t) {
            <div class="win"><span class="muted">عند الهدف الثاني</span>
              <b class="num up">+{{ pnl(t).pnl | number:'1.0-0' }} ج ({{ pnl(t).pct | number:'1.1-1' }}%)</b></div>
          }
          @if (stop(); as s) {
            <div class="loss"><span class="muted">عند وقف الخسارة</span>
              <b class="num down">{{ pnl(s).pnl | number:'1.0-0' }} ج ({{ pnl(s).pct | number:'1.1-1' }}%)</b></div>
          }
        </div>
        @if (riskPct(); as rp) {
          <p class="muted small">أقصى خسارة لو ضرب الوقف ≈ <b class="num">{{ rp | number:'1.1-1' }}%</b> من ميزانيتك.</p>
        }
      } @else {
        <p class="muted">الميزانية أقل من سعر سهم واحد ({{ price() | number:'1.2-2' }} ج).</p>
      }
      <p class="muted small">أرقام تقديرية: من غير ضرائب أو رسوم غير العمولة المكتوبة، وبفرض التنفيذ عند الأسعار بالظبط (الانزلاق السعري غير محسوب).</p>
    </div>
  `,
  styles: `
    .row { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; margin-bottom: 10px; }
    .chip { padding: 2px 10px; font-size: 13px; }
    .chip.sel { background: var(--accent); border-color: var(--accent); color: #fff; }
    .amount { width: 110px; }
    .fee { display: inline-flex; gap: 6px; align-items: center; margin-inline-start: auto; }
    .fee input { width: 70px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 8px; }
    .grid div { background: var(--card-2); border-radius: 8px; padding: 8px 12px; display: flex; flex-direction: column; }
    .small { font-size: 12px; margin: 8px 0 0; }
  `
})
export class BudgetCalculator {
  readonly price = input.required<number>();
  readonly target1 = input<number | null>(null);
  readonly target2 = input<number | null>(null);
  readonly stop = input<number | null>(null);

  protected state = inject(BudgetState);
  protected presets = PRESETS;

  protected r = computed(() => sizePosition(this.state.budget(), this.price(), this.state.commission()));
  protected pnl = (exit: number) => this.r().at(exit);

  protected riskPct = computed(() => {
    const s = this.stop();
    const b = this.state.budget();
    return s && b > 0 && this.r().shares > 0 ? Math.abs(Math.min(0, this.r().at(s).pnl)) / b * 100 : 0;
  });

  protected setBudget(v: string) { this.state.budget.set(Math.max(0, Number(v) || 0)); }
  protected setFee(v: string) { this.state.commission.set(Math.min(5, Math.max(0, Number(v) || 0))); }
}
