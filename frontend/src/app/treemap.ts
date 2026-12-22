export interface Rect { x: number; y: number; w: number; h: number; }
export interface TreeItem<T> { value: number; data: T; }
export type Placed<T> = Rect & { value: number; data: T };

/** Squarified treemap (Bruls et al.): بيوزّع العناصر على مستطيل بمساحات متناسبة مع قيمها. */
export function squarify<T>(items: TreeItem<T>[], rect: Rect): Placed<T>[] {
  const pos = items.filter(i => i.value > 0).sort((a, b) => b.value - a.value);
  if (!pos.length || rect.w <= 0 || rect.h <= 0) return [];

  const total = pos.reduce((s, i) => s + i.value, 0);
  const k = (rect.w * rect.h) / total;
  const areas = pos.map(i => i.value * k);
  const out: Placed<T>[] = [];

  let r = { ...rect };
  let row: number[] = [];

  const worst = (idx: number[], side: number) => {
    let s = 0, mx = 0, mn = Infinity;
    for (const i of idx) { s += areas[i]; mx = Math.max(mx, areas[i]); mn = Math.min(mn, areas[i]); }
    const s2 = s * s, w2 = side * side;
    return Math.max((w2 * mx) / s2, s2 / (w2 * mn));
  };

  const flush = () => {
    if (!row.length) return;
    const sum = row.reduce((t, i) => t + areas[i], 0);
    if (r.w >= r.h) {            // صف عمودي على الحافة الشمال
      const th = sum / r.h;
      let y = r.y;
      for (const i of row) {
        const h = areas[i] / th;
        out.push({ x: r.x, y, w: th, h, value: pos[i].value, data: pos[i].data });
        y += h;
      }
      r = { x: r.x + th, y: r.y, w: r.w - th, h: r.h };
    } else {                     // صف أفقي على الحافة العليا
      const th = sum / r.w;
      let x = r.x;
      for (const i of row) {
        const w = areas[i] / th;
        out.push({ x, y: r.y, w, h: th, value: pos[i].value, data: pos[i].data });
        x += w;
      }
      r = { x: r.x, y: r.y + th, w: r.w, h: r.h - th };
    }
    row = [];
  };

  for (let i = 0; i < pos.length; i++) {
    const side = Math.min(r.w, r.h);
    if (!row.length || worst([...row, i], side) <= worst(row, side)) row.push(i);
    else { flush(); row.push(i); }
  }
  flush();
  return out;
}

/** لون الخلية حسب نسبة التغير: أحمر ← رمادي ← أخضر، بتشبع عند ±5%. */
export function heatColor(pct: number | null | undefined): string {
  if (pct === null || pct === undefined) return '#2a3247';
  const t = Math.max(-1, Math.min(1, pct / 5));
  const neutral = [42, 50, 71];
  const target = t >= 0 ? [22, 163, 74] : [220, 38, 38];
  const a = Math.abs(t);
  return `rgb(${neutral.map((n, i) => Math.round(n + (target[i] - n) * a)).join(',')})`;
}
