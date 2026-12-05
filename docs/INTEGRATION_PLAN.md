# Integration plan (updated 5 Dec 2026)

## Confirmed strategy rules

- Chart timeframe: 15 minutes
- EMA: 5
- RSI: 14 (Wilder calculation)
- Pivot confirmation: exactly 2 candles on the left and 2 on the right; equal-price ties are not pivots.
- BUY: compare the two latest confirmed price-low pivots. Hidden bullish divergence means the newer price low is higher, while RSI at that newer price pivot is lower. The pivot is not usable until its second right-hand candle closes. On that confirmation candle, require a bullish candle close above EMA 5.
- SELL: compare the two latest confirmed price-high pivots. Hidden bearish divergence means the newer price high is lower, while RSI at that newer price pivot is higher. On that confirmation candle, require a bearish candle close below EMA 5.
- RSI is sampled at the corresponding price-pivot candles. No RSI overbought/oversold threshold is imposed.
- Signal engine returns a stop reference at the divergence swing and a planning target of 3R. It does not calculate broker volume or place orders.

This is a deterministic first-pass interpretation for testing. It must be compared against chart examples and historical data before any execution is connected.

## What the services actually do

### Goldwick
Goldwick's official site advertises JSON webhook alerts. An alert can POST a user-defined message to a public HTTPS URL; placeholders include ticker, close, interval and time. Goldwick is a charting/analysis product, not a broker execution terminal.

Important nuance: Goldwick's feature documentation says price alerts are monitored server-side, while indicator/drawing/script alerts run while the chart is open. Since the planned EMA 5 + RSI + Hidden Divergence condition is a script/indicator condition, do not assume it will fire with the phone/browser closed. Verify this with a test alert before relying on it.

### cTrader
cTrader Open API supports market data and trading operations. It requires registering an application, getting it approved, then obtaining user authorization through OAuth. Trading permission is broader than read-only permission. Keep all credentials outside GitHub.

cTrader Cloud runs cBots independently of the phone. Official documentation currently states that demo cloud instances have a maximum 7-day runtime and then stop automatically; live accounts have different limits. Thus demo cloud execution is not guaranteed to stay uninterrupted forever.

## Recommended staged architecture

1. **Signal engine:** implemented in `signal_engine.py`; unit tests are in `test_signal_engine.py`; GitHub Actions runs the tests.
2. **Chart validation:** compare BUY/SELL results with manually marked 15m chart examples and historical candles. Confirm the pivot/divergence interpretation is the one intended.
3. **Goldwick alert validation:** configure a test webhook and confirm the exact JSON payload and delivery behavior. A single alert with price/time placeholders does not contain the full OHLC history needed by this engine.
4. **Receiver:** deploy a small HTTPS webhook receiver outside GitHub Pages. GitHub stores the source code; it is not the running webhook server. The receiver must authenticate requests, validate symbols/fields, timestamp and reject stale/duplicate signals.
5. **cTrader connection:** choose either a cBot running inside cTrader Cloud or an external service using cTrader Open API. Open API requires app approval and OAuth; a Cloud cBot is a separate in-platform route.
6. **Demo only:** test with BlackBull cTrader Demo, fixed minimal volume, strict max-loss and a kill switch. Compare signals and fills before considering live use.

## Current blockers

- Confirm signal engine output against real chart examples and historical OHLC data.
- Goldwick must provide candle history or a supported data source must supply OHLC history; one webhook alert alone is insufficient.
- Confirm whether Goldwick's script alert remains active while its chart is closed.
- No HTTPS receiver has been deployed.
- If the Open API route is selected, the cTrader application must be registered/approved and OAuth authorization completed. Never share credentials in chat or commit them to GitHub.

## Never do

- Never commit API client secrets, cTrader tokens, broker passwords, API keys, or private account identifiers.
- Never send credentials in screenshots or chat messages.
- Never place live orders from a public webhook without authentication and risk limits.
- Never claim that a GitHub Pages site is an always-on backend.
- Never claim uninterrupted 24/7 demo cloud runtime: the documented demo instance limit is 7 days.
