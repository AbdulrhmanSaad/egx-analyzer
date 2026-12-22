import { Component, inject, model, signal } from '@angular/core';
import { catchError, of } from 'rxjs';
import { Api } from './api';
import { INDEX_OPTIONS, IndexFilter } from './labels';
import { MembershipInfo } from './models';

/** فلتر المؤشر (EGX30/70/100) + المتوافق مع الشريعة. مشترك بين القائمة والخريطة الحرارية. */
@Component({
  selector: 'app-membership-filter',
  template: `
    <div class="wrap">
      <div class="seg" role="group" aria-label="المؤشر">
        <span class="lbl muted">المؤشر:</span>
        @for (o of options; track o.key) {
          <button type="button" class="ghost" [class.sel]="index() === o.key" (click)="index.set(o.key)">
            {{ o.label }}@if (o.key && count(o.key) !== null) { <small class="cnt">{{ count(o.key) }}</small> }
          </button>
        }
      </div>

      <button type="button" class="ghost sharia" [class.sel]="sharia()" (click)="sharia.set(!sharia())"
              [title]="tip()">
        ☪ متوافق مع الشريعة (EGX33)@if (info()) { <small class="cnt">{{ info()!.shariaCount }}</small> }
      </button>

      @if (index() || sharia()) {
        <button type="button" class="ghost clear" (click)="index.set(''); sharia.set(false)">مسح الفلتر ✕</button>
      }
    </div>
    @if (sharia() || index() === 'EGX70' || index() === 'EGX100') {
      <p class="warn muted">{{ tip() }}</p>
    }
  `,
  styles: `
    .wrap { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
    .seg { display: inline-flex; gap: 4px; align-items: center; }
    .lbl { margin-inline-end: 4px; }
    button.ghost { padding: 4px 12px; font-size: 14px; }
    button.sel { background: var(--accent); border-color: var(--accent); color: #fff; }
    button.sharia.sel { background: #16805a; border-color: #16805a; }
    .cnt { opacity: .75; margin-inline-start: 4px; }
    .clear { color: var(--muted); }
    .warn { font-size: 12px; margin: 6px 0 0; }
  `
})
export class MembershipFilter {
  readonly index = model<IndexFilter>('');
  readonly sharia = model(false);

  protected options = INDEX_OPTIONS;
  protected info = signal<MembershipInfo | null>(null);

  constructor() {
    inject(Api).memberships().pipe(catchError(() => of(null))).subscribe(i => this.info.set(i));
  }

  protected count(k: IndexFilter): number | null {
    const i = this.info();
    if (!i) return null;
    return k === 'EGX30' ? i.egx30Count : k === 'EGX70' ? i.egx70Count : k === 'EGX100' ? i.egx100Count : null;
  }

  protected tip(): string {
    const i = this.info();
    return 'قوايم EGX70 وEGX33 الشرعي من مصدر غير رسمي'
      + (i?.asOf ? ` (محدّثة بتاريخ ${i.asOf})` : '')
      + '. السهم اللي خارج قايمة الشريعة مش بالضرورة غير متوافق. راجع القايمة الرسمية على موقع البورصة قبل أي قرار.';
  }
}
