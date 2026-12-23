# EGX Analyzer

A personal website for the Egyptian Exchange (EGX). It shows stock prices (delayed 15 minutes), support and resistance levels and technical indicators for each stock, and AI-written analysis in Arabic. The interface is in Arabic (right-to-left).

**Live site:** http://egxanalyzer.doasp.net (free hosting, so it may be asleep or slow on the first visit)

- `backend/`: .NET 10 Web API + SQLite (fetches prices, history and news in the background)
- `frontend/`: Angular 21 (RTL)

## Running it

```bash
# 1) The API (port 5089)
cd backend/EgxAnalyzer.Api
dotnet run

# 2) The frontend (port 4200, proxies /api)
cd frontend
npm install
npm start
```

Open http://localhost:4200. The first run downloads 5 years of history for every stock in the background (about 5–10 minutes). Prices appear right away; levels and indicators appear for each stock once its history arrives.

## AI analysis

This needs an API key. The settings are `Ai:BaseUrl`, `Ai:Model` and `Ai:ApiKey`. Keep the key in user-secrets, not in the project files:

```bash
cd backend/EgxAnalyzer.Api
dotnet user-secrets init
dotnet user-secrets set "Ai:ApiKey" "<your key>"
```

**OpenAI** (default): `Ai:BaseUrl = https://api.openai.com/v1`, `Ai:Model = gpt-4.1-mini`.

**Gemini** (OpenAI-compatible endpoint):

```bash
dotnet user-secrets set "Ai:BaseUrl" "https://generativelanguage.googleapis.com/v1beta/openai/"
dotnet user-secrets set "Ai:Model" "gemini-2.5-flash"
```

The analysis is generated when you press the "توليد تحليل" (Generate analysis) button on a stock's page, and is saved for the rest of the day.

### On a public site (`PublicMode=true`)

Visitors only see saved results. The generate buttons appear for the owner alone:

1. On the server, set the environment variables `OwnerKey` (a random secret of at least 16 characters) and `Ai__ApiKey`.
2. Open `/owner` on the site once per browser and enter the `OwnerKey`.

The key is sent with each request, so turn on HTTPS before relying on it.

## Session info and heatmap

- **Session panel** (top of the home page): session status (pre-open / open / closed / holiday), a countdown to the open or close, session hours (10:00–14:30 Cairo time, Sunday–Thursday), the EGX30, EGX70 and EGX100 indices, market breadth (up / flat / down), and total traded value and volume.
- **Heatmap** (`/heatmap`): one tile per stock, sized by market cap or traded value and colored by percentage change (±5%), grouped by sector. It refreshes every minute.
- The "official holiday" status is inferred: the session should be open (after 10:30) but the last trading day in the data is before today. The app has no official holiday calendar.

## Index and Sharia filters

The stock list and the heatmap have **EGX30 / EGX70 / EGX100** buttons (filter by index membership) and a **☪ Sharia-compliant (EGX33)** button. You can combine them, for example EGX70 + Sharia.

- **EGX30** is fetched automatically from TradingView.
- **EGX70 and Sharia** come from `backend/EgxAnalyzer.Api/memberships.json`, sourced from Investing.com (**unofficial**). EGX100 = EGX30 + EGX70 and is calculated automatically.
- "Sharia-compliant" only means **the stock is in the EGX33 Sharia index**. A stock that isn't on the list is not necessarily non-compliant, and conventional banks are naturally excluded. Check the official list on the exchange's website (egx.com.eg → index constituents) before any decision.
- The indices are reviewed every 6 months (February and August). Update the file after each review; it is reloaded automatically without a restart. (`asOf` in the file appears in the filter's tooltip.)

## Budget calculator

Available on every pick (the daily picks page) and on every stock page. Choose a budget (500 to 50,000 EGP, or type an amount) to see the number of shares, the cost, the cash left over, the profit at both targets and the loss at the stop. There is a **commission %** field (default 0; enter your broker's buy and sell commission). The figures are estimates and exclude taxes and slippage. Budget and commission are saved in the browser.

## 8-step screener (`/screener`)

Every EGP stock goes through 8 steps in order. You can switch any step off or on from the page. API: `GET /api/screener`.

1. Price above the 200-day average
2. Price above the 100-day average
3. Price above the 50-day average
4. Price within ±3% of the 20-day average
5. Average traded value of at least 2 million EGP a day (30 sessions)
6. Profit for the fiscal year to date is higher than in the same period last year, and the statements are not late
7. Large trades over the last 14 days are net buying
8. No warning, fine, lawsuit, capital increase or merger in the last 30 days

- **❔ is not a pass:** a step with missing data is shown as "needs review", and the stock is not counted as passing.
- **Sources (unofficial):** TradingView for steps 1–6, and raylcharts.com for large trades and disclosures (and for company results when TradingView is behind). Large trades are available as tables only from 14 December 2026 (images before that); the page shows how many sessions are covered.
- Disclosures are scanned by keyword, so news can be missed. Check the exchange's website before any decision. This screener has not been backtested.

## Pick results (`/track-record`)

- **Actual picks:** every pick is saved and followed for up to 5, 10 or 20 sessions. It either reaches the first target before the stop (win), hits the stop first (loss; if both happen on the same day, the stop is assumed to come first), or runs out of time. This fills up over time, because picks are generated every trading day at 8 PM.
- **Backtest (simulation):** replays the same pick rules over the last year (one day per week), using only the data available up to each day, and compares them with the average of all scanned stocks. It takes about 10 seconds and is cached for an hour. API: `GET /api/recommendations/backtest?horizon=10`.
- **Backtest limits:** it uses no historical fundamentals, covers only currently listed stocks (survivorship bias), and ignores commissions and slippage. Past performance does not guarantee future results.

## Data cleaning: stock splits

The raw data contains impossible jumps (beyond the exchange's ±10% daily limit), caused by splits and bonus shares, Yahoo's retroactive adjustments, and different price units between the two sources. `Analysis/CandleAdjuster.cs` detects them and adjusts older history retroactively (in memory only; the database is unchanged). This applies to the chart, levels, indicators, picks and backtest. There is also a quality filter: a stock whose history is flat candles with zero volume (such as ORAS on Yahoo) is not scored.

## Findings on pick quality

The `backend/EgxAnalyzer.Research` tool measures which pick factors predict 10-session returns (over ~4 years, ~95 days, ~140 stocks a day), with separate training (60%) and test (40%) periods:

- The current pick score is **weak and slightly inverse**: IC = -0.04 (t ≈ -3), consistent across training and test. The strongest factors are high volatility (ATR), 3-month momentum and distance from the 200-day average, and all three are followed by **lower** returns. Breakout, MACD, RSI and reward/risk show no significance.
- Every alternative ranking I tried (low volatility, composite, inverted score...) **failed in the test period**: whatever looked good in training fell to zero or worse (for example "lowest volatility": +0.64% in training, -1.10% in test).
- Conclusion: I left the rules unchanged, because no alternative held up. The picks perform close to the market average (about 19% of stocks gain +8% within 10 sessions, both in the whole market and among the picks), so treat them as a research list, not a forecast.
- To run it again: `dotnet run --project backend/EgxAnalyzer.Research -- <path to egx.db> report.txt 1000 10`.

## Daily picks (8 PM)

Every trading day at **8 PM Cairo time**, the API generates the 5 stocks with the best bullish technical setups and shows them on the daily picks page. If the API was off at 8 PM and you start it later, it generates them on startup. There is also a "توليد الآن" (Generate now) button; on a public site only the owner sees it.

Scoring uses fixed rules (out of 100): trend (moving averages) + momentum (RSI/MACD) + breakout and volume + relative strength against the market + reward/risk + fundamentals. Each pick comes with two targets and a stop loss based on support and resistance, and an AI explanation in Arabic (if a key is configured).

Illiquid stocks (under 1 million EGP traded a day) and stocks with fewer than 200 sessions of history are excluded. This ranks the best technical setups; it is not a guaranteed prediction, and in a weak market there may be no picks at all.

## Data sources (unofficial)

| Data | Source |
|---|---|
| Delayed prices + fundamentals | TradingView scanner (`/egypt/scan`) |
| Daily history | Yahoo Finance chart API (symbol + `.CA`) |
| News | Google News RSS |
| Large trades, disclosures, company results | raylcharts.com |

These sources are suitable for personal use only and may change or stop working. Each one sits behind an interface in `Providers/`, so it is easy to replace.

## Hosting

In production one process serves both the API and the built frontend from `wwwroot`. Set `PublicMode=true` on any site other people can open: it blocks every request that generates or changes data, except the owner's (see [On a public site](#on-a-public-site-publicmodetrue)). The database is created in the `data` folder next to the app, so keep that folder when you update.

### Windows / IIS (used by the live site, on MonsterASP.NET)

```bash
cd frontend && npm ci && npx ng build && cd ..
dotnet publish backend/EgxAnalyzer.Api -c Release -r win-x86 --self-contained false -o publish
mkdir -p publish/wwwroot && cp -r frontend/dist/frontend/browser/. publish/wwwroot/
```

Add `publish/appsettings.Production.json`:

```json
{
  "PublicMode": true,
  "Ai": {
    "BaseUrl": "https://generativelanguage.googleapis.com/v1beta/openai/",
    "Model": "gemini-3.1-flash-lite"
  }
}
```

Stop the site, upload the contents of `publish`, then start it again. Set the secrets (`OwnerKey`, `Ai__ApiKey`) as environment variables on the server, never in a file here.

- **Use `win-x86`.** The free plan runs a 32-bit application pool, and a 64-bit build fails there with error 500.30.
- **The 8 PM picks need the app to be awake.** The free plan can put it to sleep when nobody visits. If it wakes up later the same evening, it generates them then.
- The free plan has 256 MB of memory, and HTTPS has to be requested from support.

### Docker

Every push to `main` runs the tests and publishes `ghcr.io/abdulrhmansaad/egx-analyzer:latest`. On a server with Docker, `deploy/compose.yml` runs it behind Caddy, which handles HTTPS. Put `SITE_ADDRESS=<your domain>` in `deploy/.env`, then:

```bash
cd deploy
docker compose up -d
```

## Tests

```bash
cd backend
dotnet test
```

> ⚠️ The analysis is automated and for information only. It is not a recommendation to buy or sell.
