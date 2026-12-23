import { HttpClient, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';

const STORAGE_KEY = 'egx-owner-key';

/** كلمة السر بتتبعت مع طلبات الـ API بتاعتنا بس. */
export const ownerKeyInterceptor: HttpInterceptorFn = (req, next) => {
  const key = localStorage.getItem(STORAGE_KEY);
  return next(key && req.url.startsWith('/api/') ? req.clone({ setHeaders: { 'X-Owner-Key': key } }) : req);
};

/** هل المتصفح ده مسموحله يشغّل التوليد؟ على الجهاز المحلي دايمًا آه، وعلى النسخة العامة لصاحب الموقع بس. */
@Injectable({ providedIn: 'root' })
export class Owner {
  private http = inject(HttpClient);

  readonly canGenerate = signal(false);

  constructor() { this.check(); }

  check(done?: (result: 'ok' | 'denied' | 'offline') => void) {
    this.http.get<{ canGenerate: boolean }>('/api/access').subscribe({
      next: a => { this.canGenerate.set(a.canGenerate); done?.(a.canGenerate ? 'ok' : 'denied'); },
      error: () => { this.canGenerate.set(false); done?.('offline'); }
    });
  }

  save(key: string) { localStorage.setItem(STORAGE_KEY, key); }

  forget() {
    localStorage.removeItem(STORAGE_KEY);
    this.check();
  }
}
