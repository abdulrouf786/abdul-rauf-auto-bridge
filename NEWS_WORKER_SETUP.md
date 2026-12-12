# News Calendar Worker (demo-only)

This repository file adds a Cloudflare Worker adapter for the Forex Factory weekly calendar.

## Routes

- `GET /health` — service status.
- `GET /news` — upcoming calendar events classified for the six configured FX pairs.

## Current safety behavior

- High-impact / RED events are excluded.
- Medium / ORANGE and Low / YELLOW events are returned as eligible.
- Events are mapped to the affected configured pair(s).
- Event time is also formatted for Pakistan time (Asia/Karachi).
- If the calendar request fails, the endpoint returns an error and explicitly reports that trading must remain disabled.
- This worker does not connect to cTrader and does not place orders. Trading remains disabled.

## Deploy

1. Open the Cloudflare dashboard and select the existing Worker intended for this bridge.
2. Replace its worker script with the contents of `news-worker.js`.
3. Deploy.
4. Open `https://YOUR-WORKER.workers.dev/health` and confirm `ok: true`.
5. Open `https://YOUR-WORKER.workers.dev/news` and inspect the event list.

Do not put broker passwords, cTrader access tokens, or other secrets in this file or in GitHub.

## Important

The actual trading bot is not complete. A cTrader execution component, authenticated broker connection, demo-account validation, duplicate-order protection, and a precisely agreed event trading window are still required. Do not enable live trading from this calendar endpoint alone.
