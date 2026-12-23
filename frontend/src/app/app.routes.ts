import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./stock-list').then(m => m.StockList), title: 'محلل البورصة المصرية' },
  { path: 'heatmap', loadComponent: () => import('./heatmap').then(m => m.Heatmap), title: 'الخريطة الحرارية' },
  { path: 'screener', loadComponent: () => import('./screener').then(m => m.ScreenerPage), title: 'فلتر الـ 8 خطوات' },
  { path: 'track-record', loadComponent: () => import('./track-record').then(m => m.TrackRecordPage), title: 'سجل نتائج الترشيحات' },
  { path: 'picks', loadComponent: () => import('./picks').then(m => m.Picks), title: 'ترشيحات اليوم' },
  { path: 'stock/:symbol', loadComponent: () => import('./stock-detail').then(m => m.StockDetail) },
  { path: 'owner', loadComponent: () => import('./owner-page').then(m => m.OwnerPage), title: 'دخول صاحب الموقع' },
  { path: '**', redirectTo: '' }
];
