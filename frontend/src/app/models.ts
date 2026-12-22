export interface StockListItem {
  symbol: string;
  name: string;
  nameAr: string | null;
  sector: string | null;
  price: number | null;
  changePercent: number | null;
  volume: number | null;
  marketCap: number | null;
  priceEarnings: number | null;
  egx30: boolean;
  egx70: boolean;
  egx100: boolean;
  sharia: boolean;
}

export interface MembershipInfo {
  asOf: string | null;
  source: string | null;
  note: string | null;
  egx30Count: number;
  egx70Count: number;
  egx100Count: number;
  shariaCount: number;
}

export type SessionPhase = 'Weekend' | 'PreOpen' | 'Open' | 'NoTrading' | 'Closed';

export interface SessionInfo {
  phase: SessionPhase;
  nextEvent: 'open' | 'close';
  nextEventAtUtc: string;
  nowUtc: string;
  openTime: string;
  closeTime: string;
  lastTradingDate: string | null;
}

export interface IndexQuote {
  symbol: string;
  nameAr: string;
  price: number;
  changePercent: number;
  high: number | null;
  low: number | null;
}

export interface MarketSummary {
  updatedAt: string | null;
  sessionOpen: boolean;
  session: SessionInfo;
  indices: IndexQuote[];
  breadth: { up: number; down: number; flat: number; total: number };
  totals: { tradedStocks: number; volume: number; value: number };
  gainers: StockListItem[];
  losers: StockListItem[];
  mostActive: StockListItem[];
}

export interface StockDetails extends StockListItem {
  industry: string | null;
  open: number | null;
  high: number | null;
  low: number | null;
  eps: number | null;
  priceBook: number | null;
  returnOnEquity: number | null;
  debtToEquity: number | null;
  dividendYield: number | null;
  revenue: number | null;
  netIncome: number | null;
  quoteUpdatedAt: string | null;
}

export interface CandleDto {
  date: string;
  open: number;
  high: number;
  low: number;
  close: number;
  volume: number;
  sma20: number | null;
  sma50: number | null;
  sma200: number | null;
}

export interface Signal { text: string; tone: 'Bullish' | 'Bearish' | 'Neutral'; }

export interface Indicators {
  sma20: number | null; sma50: number | null; sma200: number | null; ema20: number | null;
  rsi14: number | null; macd: number | null; macdSignal: number | null; macdHistogram: number | null;
  bollingerUpper: number | null; bollingerMiddle: number | null; bollingerLower: number | null;
  atr14: number | null; avgVolume20: number | null;
  signals: Signal[];
}

export interface Level {
  price: number;
  kind: 'Swing' | 'MovingAverage' | 'Extreme52w' | 'Pivot';
  label: string;
  strength: 'Weak' | 'Medium' | 'Strong';
  touches: number;
  distancePct: number;
}

export interface PivotSet { p: number; r1: number; r2: number; r3: number; s1: number; s2: number; s3: number; }

export interface LevelsResult {
  price: number;
  atr: number;
  supports: Level[];
  resistances: Level[];
  dailyPivot: PivotSet | null;
  weeklyPivot: PivotSet | null;
}

export interface NewsItem { id: number; title: string; url: string; source: string | null; publishedAt: string; }

export interface AiScenario { name: string; description: string; levels: number[] | null; }

export interface AiAnalysisResult {
  trend: string;
  technicalSummary: string;
  fundamentalSummary: string;
  newsSummary: string;
  scenarios: AiScenario[];
  risks: string[];
}

export interface RecommendationPick {
  rank: number;
  symbol: string;
  name: string;
  nameAr: string | null;
  sharia: boolean;
  price: number;
  score: number;
  target1: number;
  target2: number;
  stopLoss: number;
  rewardRisk: number;
  upsidePct: number;
  reasons: string[];
  summary: string | null;
}

export interface RecommendationBatch {
  date: string;
  createdAt: string;
  model: string | null;
  nextRunAt: string;
  picks: RecommendationPick[];
  disclaimer: string;
}

export interface TradePlan {
  price: number;
  target1: number;
  target2: number;
  stopLoss: number;
  rewardRisk: number;
  upsidePct: number;
}

export type OutcomeKind = 'Open' | 'Target1' | 'Stop' | 'Expired';

export interface OutcomeStats {
  picks: number;
  closed: number;
  open: number;
  target1: number;
  stops: number;
  expired: number;
  winRatePct: number;
  stopRatePct: number;
  avgReturnPct: number;
  avgWinPct: number;
  avgLossPct: number;
  avgDays: number;
  target2Pct: number;
}

export interface TrackPick {
  date: string;
  rank: number;
  symbol: string;
  name: string;
  nameAr: string | null;
  price: number;
  target1: number;
  target2: number;
  stopLoss: number;
  score: number;
  outcome: OutcomeKind;
  days: number;
  returnPct: number;
  maxGainPct: number;
  maxDrawdownPct: number;
  reachedTarget2: boolean;
  exitDate: string | null;
  lastClose: number | null;
}

export interface TrackRecord {
  horizon: number;
  stats: OutcomeStats;
  picks: TrackPick[];
}

export interface BacktestPick {
  symbol: string;
  date: string;
  price: number;
  target1: number;
  stop: number;
  score: number;
  outcome: OutcomeKind;
  days: number;
  returnPct: number;
  holdReturnPct: number;
}

export interface BacktestResult {
  dates: number;
  step: number;
  horizon: number;
  topN: number;
  from: string;
  to: string;
  stats: OutcomeStats;
  picksHoldReturnPct: number;
  universeHoldReturnPct: number;
  winVsUniversePct: number;
  recent: BacktestPick[];
  elapsedSeconds: number;
}

export type StepStatus = 'Pass' | 'Fail' | 'Unknown';

export interface StepResult { status: StepStatus; detail: string; }

export interface ScreenerRow {
  symbol: string;
  name: string;
  nameAr: string | null;
  sector: string | null;
  sharia: boolean;
  price: number;
  /** بنفس ترتيب الخطوات الـ 8. */
  steps: StepResult[];
  plan: { confirmLevel: number | null; sma50: number | null; lastLow: number | null };
}

export interface ScreenerReport {
  generatedAt: string;
  bigTradeSessions: number;
  bigTradesFrom: string | null;
  bigTradesTo: string | null;
  unavailableSources: string[];
  stocks: ScreenerRow[];
}

export interface AnalysisDto {
  symbol: string;
  date: string;
  model: string;
  createdAt: string;
  analysis: AiAnalysisResult;
  disclaimer: string;
}
