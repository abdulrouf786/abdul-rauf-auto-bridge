# Abdul Rauf Auto Bridge

A separate, demo-first integration project for Goldwick alerts and BlackBull cTrader.

## Current status

**Signal-validation engine added; no webhook server or broker order execution is deployed.** This repository is separate from ICT Baba / ICT Scanner.

- Strategy: EMA 5 + RSI 14 + Hidden Divergence
- Timeframe: 15-minute candles
- Pivot: 2 candles left + 2 candles right
- BUY: hidden bullish divergence at a confirmed price-low pivot, then the confirming candle closes bullish and above EMA 5
- SELL: hidden bearish divergence at a confirmed price-high pivot, then the confirming candle closes bearish and below EMA 5
- Stop reference: confirmed divergence swing; take-profit planning reference: 3R
- Output is a signal only. It does not place orders.

## Run the signal engine

The engine uses only Python's standard library. Send chronological, CLOSED OHLC candles as JSON:

```json
{
  "symbol": "XAUUSD",
  "candles": [
    {"time": "2026-12-05T10:00:00Z", "open": 4200, "high": 4205, "low": 4198, "close": 4203}
  ]
}
```

At least 40 candles are required. Save the full payload as `input.json`, then run:

```bash
python signal_engine.py < input.json
python -m unittest discover -v
```

A signal is emitted only on the candle that confirms the latest pivot (the second candle to its right). This prevents using an unconfirmed swing or repeatedly emitting the same pivot signal. The RSI value is sampled at each price pivot. RSI divergence thresholds such as overbought/oversold are not added because they were not part of the agreed rules.

## Important limits

1. This is a signal calculator, not a live trading bot.
2. It assumes the input candles are closed, chronological, and all from the selected 15-minute chart.
3. The Goldwick alert must provide candle history to this engine; a single alert JSON does not contain enough OHLC history to calculate RSI/divergence.
4. No live HTTPS webhook receiver has been deployed. GitHub Pages/repository cannot run a continuously listening webhook server.
5. No cTrader credentials or broker connection are included. Never commit secrets.
6. Test on historical data and BlackBull demo before considering any order execution. No profit is guaranteed.

## Files

- `signal_engine.py` — EMA/RSI and hidden-divergence validation
- `test_signal_engine.py` — unit tests
- `.github/workflows/tests.yml` — automatic tests on GitHub
- `docs/INTEGRATION_PLAN.md` — integration stages and platform limitations
- `SECURITY.md` — secret-handling rules
