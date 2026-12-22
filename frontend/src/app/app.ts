import { Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header>
      <a routerLink="/" class="brand">📈 محلل البورصة المصرية</a>
      <nav>
        <a routerLink="/" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }">الأسهم</a>
        <a routerLink="/heatmap" routerLinkActive="on">🗺️ الخريطة الحرارية</a>
        <a routerLink="/screener" routerLinkActive="on">🔎 فلتر الـ 8 خطوات</a>
        <a routerLink="/picks" routerLinkActive="on">🎯 ترشيحات اليوم</a>
        <a routerLink="/track-record" routerLinkActive="on">📊 سجل النتائج</a>
      </nav>
      <span class="muted">الأسعار متأخرة 15 دقيقة · للاستخدام الشخصي</span>
    </header>
    <main><router-outlet /></main>
  `,
  styles: `
    header {
      display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap;
      padding: 14px 24px; border-bottom: 1px solid var(--border); background: var(--card);
    }
    .brand { font-size: 20px; font-weight: 700; color: var(--text); text-decoration: none; }
    nav { display: flex; gap: 6px; flex-wrap: wrap; }
    nav a { padding: 6px 14px; border-radius: 8px; color: var(--muted); text-decoration: none; }
    nav a.on { background: var(--card-2); color: var(--text); }
    main { max-width: 1280px; margin: 0 auto; padding: 20px 16px 48px; }
  `
})
export class App {}
