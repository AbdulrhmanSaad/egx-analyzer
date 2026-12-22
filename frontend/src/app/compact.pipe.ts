import { Pipe, PipeTransform } from '@angular/core';

/** أرقام كبيرة بصيغة مختصرة: 1.2 مليار، 350 مليون، 12 ألف. */
@Pipe({ name: 'compact' })
export class CompactPipe implements PipeTransform {
  transform(v: number | null | undefined): string {
    if (v === null || v === undefined || Number.isNaN(v)) return '—';
    const a = Math.abs(v);
    const f = (n: number, unit: string) => `${(Math.round(n * 100) / 100).toLocaleString('en-US')} ${unit}`;
    if (a >= 1e12) return f(v / 1e12, 'تريليون');
    if (a >= 1e9) return f(v / 1e9, 'مليار');
    if (a >= 1e6) return f(v / 1e6, 'مليون');
    if (a >= 1e3) return f(v / 1e3, 'ألف');
    return f(v, '').trim();
  }
}
