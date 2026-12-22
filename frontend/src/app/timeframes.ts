import { CandleDto } from './models';

export type Timeframe = 'D' | 'M';

/** متوسط متحرك بسيط؛ null لحد ما يكتمل عدد الفترات. */
export function sma(values: number[], period: number): (number | null)[] {
  const out: (number | null)[] = [];
  let sum = 0;
  values.forEach((v, i) => {
    sum += v;
    if (i >= period) sum -= values[i - period];
    out.push(i >= period - 1 ? sum / period : null);
  });
  return out;
}

/**
 * تجميع الشموع اليومية في شموع شهرية (فتح أول يوم، أعلى/أدنى الشهر، إغلاق آخر يوم، مجموع الحجم).
 * المتوسطات الشهرية SMA 6/12/24 بتتحط في نفس حقول sma20/sma50/sma200 عشان الشارت يرسمها.
 */
export function toMonthly(daily: CandleDto[]): CandleDto[] {
  const months: CandleDto[] = [];
  let key = '';
  for (const c of daily) {
    const k = c.date.slice(0, 7);
    const last = months[months.length - 1];
    if (k !== key || !last) {
      key = k;
      months.push({ ...c, date: `${k}-01`, sma20: null, sma50: null, sma200: null });
    } else {
      last.high = Math.max(last.high, c.high);
      last.low = Math.min(last.low, c.low);
      last.close = c.close;
      last.volume += c.volume;
    }
  }

  const closes = months.map(m => m.close);
  const [a, b, c] = [sma(closes, 6), sma(closes, 12), sma(closes, 24)];
  months.forEach((m, i) => { m.sma20 = a[i]; m.sma50 = b[i]; m.sma200 = c[i]; });
  return months;
}
