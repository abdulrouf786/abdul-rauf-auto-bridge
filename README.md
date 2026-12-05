# Abdul Rauf Auto Bridge

A separate, demo-first integration project for Goldwick alerts and BlackBull cTrader.

## Current status

**Planning and safety scaffold only — no live order execution is implemented.** This repository is separate from ICT Baba / ICT Scanner.

- Charting/signal source: Goldwick
- Intended broker terminal: BlackBull cTrader Demo
- Strategy under evaluation: EMA 5 + RSI + Hidden Divergence
- First stage: validate alerts and signal payloads; no orders
- Later stage: cTrader demo execution only, after the signal rules and connection method are verified

## Important architecture facts

1. Goldwick can send JSON webhook alerts to a public HTTPS URL. It does not itself place broker orders.
2. A GitHub repository or GitHub Pages site cannot receive and process incoming webhooks as a continuously running server.
3. cTrader Open API supports trading, but requires an approved application and the user's OAuth authorization. Never put the cTrader client secret or access/refresh tokens in this public repository.
4. cTrader Cloud can run cBots independently of the phone. On demo accounts, cTrader currently documents a maximum 7-day runtime per cloud instance; it must then be restarted. Do not describe this as guaranteed uninterrupted 24/7 demo operation.

## Files

- docs/INTEGRATION_PLAN.md — verified architecture and staged build plan
- examples/goldwick-alert.json — safe sample payload (not a real alert)
- SECURITY.md — secret-handling rules

## Before enabling any trade

We must confirm the exact EMA/RSI/hidden-divergence rules, symbol mapping (Goldwick vs BlackBull), timeframe, position sizing, stop-loss/take-profit, and duplicate protection. The first working version must be demo-only and must not contain a live-trading switch by default.

## Official references

- [Goldwick](https://goldwick.app/)
- [cTrader Open API](https://help.ctrader.com/open-api/)
- [cTrader Cloud features](https://help.ctrader.com/ctrader-algo/documentation/cloud-features/)
- [cTrader Open API application registration](https://help.ctrader.com/open-api/api-application/)
