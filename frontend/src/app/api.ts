import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AnalysisDto, BacktestResult, CandleDto, Indicators, LevelsResult, MarketSummary, MembershipInfo, NewsItem,
  RecommendationBatch, ScreenerReport, StockDetails, StockListItem, TradePlan, TrackRecord
} from './models';

@Injectable({ providedIn: 'root' })
export class Api {
  private http = inject(HttpClient);

  summary(): Observable<MarketSummary> {
    return this.http.get<MarketSummary>('/api/market/summary');
  }

  stocks(search?: string, sector?: string): Observable<StockListItem[]> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (sector) params = params.set('sector', sector);
    return this.http.get<StockListItem[]>('/api/stocks', { params });
  }

  stock(symbol: string) { return this.http.get<StockDetails>(`/api/stocks/${symbol}`); }
  candles(symbol: string, range: string) {
    return this.http.get<CandleDto[]>(`/api/stocks/${symbol}/candles`, { params: { range } });
  }
  indicators(symbol: string) { return this.http.get<Indicators>(`/api/stocks/${symbol}/indicators`); }
  levels(symbol: string) { return this.http.get<LevelsResult>(`/api/stocks/${symbol}/levels`); }
  news(symbol: string) { return this.http.get<NewsItem[]>(`/api/stocks/${symbol}/news`); }
  analysis(symbol: string) { return this.http.get<AnalysisDto | null>(`/api/stocks/${symbol}/analysis`); }
  plan(symbol: string) { return this.http.get<TradePlan>(`/api/stocks/${symbol}/plan`); }
  trackRecord(horizon: number) {
    return this.http.get<TrackRecord>('/api/recommendations/track-record', { params: { horizon } });
  }
  backtest(horizon: number, refresh = false) {
    return this.http.get<BacktestResult>('/api/recommendations/backtest', { params: { horizon, refresh } });
  }
  screener() { return this.http.get<ScreenerReport>('/api/screener'); }
  memberships() { return this.http.get<MembershipInfo>('/api/memberships'); }
  recommendations() { return this.http.get<RecommendationBatch | null>('/api/recommendations'); }
  refreshRecommendations() { return this.http.post<RecommendationBatch>('/api/recommendations/refresh', {}); }
  refreshAnalysis(symbol: string) {
    return this.http.post<AnalysisDto>(`/api/stocks/${symbol}/analysis/refresh`, {});
  }
}
