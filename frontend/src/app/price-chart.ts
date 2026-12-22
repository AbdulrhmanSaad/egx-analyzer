import { Component, ElementRef, OnDestroy, effect, input, viewChild } from '@angular/core';
import {
  CandlestickSeries, ColorType, HistogramSeries, IChartApi, IPriceLine, ISeriesApi,
  LineSeries, LineStyle, UTCTimestamp, createChart
} from 'lightweight-charts';
import { CandleDto, LevelsResult } from './models';

const UP = '#22c55e';
const DOWN = '#ef4444';

@Component({
  selector: 'app-price-chart',
  template: `<div #host class="host"></div>`,
  styles: `.host { width: 100%; height: 460px; direction: ltr; }`
})
export class PriceChart implements OnDestroy {
  readonly candles = input.required<CandleDto[]>();
  readonly levels = input<LevelsResult | null>(null);
  readonly showMa = input(true);

  private host = viewChild<ElementRef<HTMLDivElement>>('host');
  private chart?: IChartApi;
  private candleSeries?: ISeriesApi<'Candlestick'>;
  private volumeSeries?: ISeriesApi<'Histogram'>;
  private maSeries: ISeriesApi<'Line'>[] = [];
  private priceLines: IPriceLine[] = [];

  constructor() {
    effect(() => {
      const el = this.host()?.nativeElement;
      const candles = this.candles();
      const levels = this.levels();
      const ma = this.showMa();
      if (!el) return;
      this.ensureChart(el);
      this.render(candles, levels, ma);
    });
  }

  ngOnDestroy() { this.chart?.remove(); }

  private ensureChart(el: HTMLDivElement) {
    if (this.chart) return;
    this.chart = createChart(el, {
      autoSize: true,
      layout: { background: { type: ColorType.Solid, color: 'transparent' }, textColor: '#8b96ad' },
      grid: { vertLines: { color: '#1b2438' }, horzLines: { color: '#1b2438' } },
      rightPriceScale: { borderColor: '#243049' },
      timeScale: { borderColor: '#243049' },
      crosshair: { mode: 0 }
    });
    this.candleSeries = this.chart.addSeries(CandlestickSeries, {
      upColor: UP, downColor: DOWN, borderUpColor: UP, borderDownColor: DOWN, wickUpColor: UP, wickDownColor: DOWN
    });
    this.volumeSeries = this.chart.addSeries(HistogramSeries, { priceScaleId: 'vol', priceFormat: { type: 'volume' } });
    this.chart.priceScale('vol').applyOptions({ scaleMargins: { top: 0.82, bottom: 0 } });
    this.candleSeries.priceScale().applyOptions({ scaleMargins: { top: 0.05, bottom: 0.22 } });

    this.maSeries = [['#f59e0b', 1], ['#4f8cff', 1], ['#c084fc', 2]].map(([color, width]) =>
      this.chart!.addSeries(LineSeries, {
        color: color as string, lineWidth: width as 1 | 2, priceLineVisible: false, lastValueVisible: false, crosshairMarkerVisible: false
      }));
  }

  private render(candles: CandleDto[], levels: LevelsResult | null, ma: boolean) {
    if (!this.candleSeries || !this.volumeSeries) return;
    const t = (d: string) => d as unknown as UTCTimestamp; // lightweight-charts بتقبل 'yyyy-MM-dd'

    this.candleSeries.setData(candles.map(c => ({ time: t(c.date), open: c.open, high: c.high, low: c.low, close: c.close })));
    this.volumeSeries.setData(candles.map(c => ({
      time: t(c.date), value: c.volume, color: c.close >= c.open ? 'rgba(34,197,94,.35)' : 'rgba(239,68,68,.35)'
    })));

    const keys = ['sma20', 'sma50', 'sma200'] as const;
    keys.forEach((k, i) => this.maSeries[i].setData(
      ma ? candles.filter(c => c[k] !== null).map(c => ({ time: t(c.date), value: c[k]! })) : []));

    this.priceLines.forEach(l => this.candleSeries!.removePriceLine(l));
    this.priceLines = [];
    if (levels) {
      const add = (price: number, color: string, title: string, strong: boolean) =>
        this.priceLines.push(this.candleSeries!.createPriceLine({
          price, color, title, lineWidth: strong ? 2 : 1, lineStyle: strong ? LineStyle.Solid : LineStyle.Dashed, axisLabelVisible: true
        }));
      levels.supports.forEach(l => add(l.price, UP, 'دعم', l.strength === 'Strong'));
      levels.resistances.forEach(l => add(l.price, DOWN, 'مقاومة', l.strength === 'Strong'));
    }

    this.chart?.timeScale().fitContent();
  }
}
