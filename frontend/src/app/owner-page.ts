import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Owner } from './owner';

/** صفحة من غير لينك في القايمة: صاحب الموقع بيفتحها مرة واحدة على كل جهاز. */
@Component({
  selector: 'app-owner-page',
  imports: [FormsModule],
  template: `
    <section class="card">
      <h1>🔑 دخول صاحب الموقع</h1>
      @if (owner.canGenerate()) {
        <p>✅ الجهاز ده يقدر يولّد الترشيحات وتحليل الذكاء الاصطناعي.</p>
        <button (click)="owner.forget()">خروج من الجهاز ده</button>
      } @else {
        <p class="muted">اكتب كلمة السر (OwnerKey) اللي حطيتها على السيرفر. هتتحفظ على المتصفح ده بس.</p>
        <form (ngSubmit)="submit()">
          <input type="password" name="key" aria-label="كلمة السر" autocomplete="current-password" dir="ltr" [(ngModel)]="key" />
          <button type="submit" [disabled]="!key.trim() || busy()">دخول</button>
        </form>
        @if (error()) { <p class="err" role="alert">{{ error() }}</p> }
      }
    </section>
  `,
  styles: `
    .card { max-width: 520px; margin: 24px auto; }
    h1 { margin: 0 0 8px; font-size: 22px; }
    form { display: flex; gap: 10px; }
    input { flex: 1; min-width: 0; }
    .err { color: var(--down); }
  `
})
export class OwnerPage {
  protected owner = inject(Owner);
  protected key = '';
  protected busy = signal(false);
  protected error = signal('');

  protected submit() {
    this.busy.set(true);
    this.error.set('');
    this.owner.save(this.key.trim());
    this.owner.check(result => {
      this.busy.set(false);
      if (result === 'ok') { this.key = ''; return; }
      if (result === 'denied') this.owner.forget();
      this.error.set(result === 'denied' ? 'كلمة السر غلط، أو لسه متضبطتش على السيرفر.' : 'تعذّر الاتصال بالخادم.');
    });
  }
}
