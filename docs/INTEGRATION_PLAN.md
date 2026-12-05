# Integration plan (verified 5 Dec 2026)

## Saved strategy settings to carry forward

The user's earlier setup specifies:
- Chart timeframe: 15 minutes
- EMA: 5
- RSI: 14
- BUY: bullish hidden divergence, followed by a bullish momentum candle closing above EMA 5; entry only after candle close
- SELL: bearish hidden divergence, followed by a bearish momentum candle closing below EMA 5; entry only after candle close
- Trend context: HH + HL for uptrend; LH + LL for downtrend. EMA 50/200 are excluded.
- Stop loss: below the hidden-bullish swing low for BUY; above the hidden-bearish swing high for SELL
- Take profit: 3R (risk/reward 1:3)
- Previously listed symbols: XAUUSD, EURUSD, GBPUSD, USDJPY
- One open position per symbol

The exact pivot/swing confirmation algorithm and RSI divergence pivot matching still need to be made deterministic before coding order logic. No RSI overbought/oversold threshold has been specified; do not invent one.

## What the services actually do

### Goldwick
Goldwick's official site advertises JSON webhook alerts. An alert can POST a user-defined message to a public HTTPS URL; placeholders include ticker, close, interval and time. Goldwick is a charting/analysis product, not a broker execution terminal.

Important nuance: Goldwick's feature documentation says price alerts are monitored server-side, while indicator/drawing/script alerts run while the chart is open. Since the planned EMA 5 + RSI + Hidden Divergence condition is a script/indicator condition, do not assume it will fire with the phone/browser closed. Verify this with a test alert before relying on it.

### cTrader
cTrader Open API supports market data and trading operations. It requires registering an application, getting it approved, then obtaining user authorization through OAuth. Trading permission is broader than read-only permission. Keep all credentials outside GitHub.

cTrader Cloud runs cBots independently of the phone. Official documentation currently states that demo cloud instances have a maximum 7-day runtime and then stop automatically; live accounts have different limits. Thus demo cloud execution is not guaranteed to stay uninterrupted forever.

## Recommended staged architecture

1. **Signal specification:** preserve the saved settings above and define the exact pivot/swing confirmation algorithm and divergence matching rule.
2. **Goldwick alert validation:** configure a test webhook and confirm the exact JSON payload and delivery behavior. Do not use a real trading endpoint yet.
3. **Receiver:** deploy a small HTTPS webhook receiver outside GitHub Pages. GitHub stores the source code; it is not the running webhook server. The receiver must authenticate requests, validate symbols/fields, timestamp and reject stale/duplicate signals.
4. **cTrader connection:** choose either a cBot running inside cTrader Cloud or an external service using cTrader Open API. Open API requires app approval and OAuth; a Cloud cBot is a separate in-platform route.
5. **Demo only:** test with BlackBull cTrader Demo, fixed minimal volume, strict max-loss and a kill switch. Compare signals and fills before considering live use.

## Current blockers

- Exact pivot/swing confirmation and hidden-divergence matching rules are not specified.
- Confirm whether Goldwick's script alert remains active while its chart is closed.
- If the Open API route is selected, the cTrader application must be registered/approved and OAuth authorization completed. Never share credentials in chat or commit them to GitHub.

## Never do

- Never commit API client secrets, cTrader tokens, broker passwords, API keys, or private account identifiers.
- Never send credentials in screenshots or chat messages.
- Never place live orders from a public webhook without authentication and risk limits.
- Never claim that a GitHub Pages site is an always-on backend.
- Never claim uninterrupted 24/7 demo cloud runtime: the documented demo instance limit is 7 days.
