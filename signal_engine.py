#!/usr/bin/env python3
"""Demo-first EMA5 + RSI14 hidden-divergence signal validator.

Input: JSON object {"candles": [{"time","open","high","low","close"}, ...]}
Candles must be chronological and represent CLOSED 15-minute bars.
Output: one JSON signal object. This module NEVER sends broker orders.
"""
from __future__ import annotations

import json
import sys
from dataclasses import dataclass, asdict
from typing import Any

LEFT = 2
RIGHT = 2
EMA_PERIOD = 5
RSI_PERIOD = 14
TIMEFRAME = "15m"


@dataclass(frozen=True)
class Signal:
    signal: str
    symbol: str
    timeframe: str
    candle_time: str
    close: float
    ema5: float
    rsi14: float
    pivot_time: str
    pivot_price: float
    pivot_rsi: float
    stop_reference: float
    take_profit_r_multiple: float = 3.0
    status: str = "DEMO_SIGNAL_ONLY"


def ema(values: list[float], period: int) -> list[float | None]:
    out: list[float | None] = [None] * len(values)
    if len(values) < period:
        return out
    seed = sum(values[:period]) / period
    out[period - 1] = seed
    alpha = 2.0 / (period + 1)
    current = seed
    for i in range(period, len(values)):
        current = values[i] * alpha + current * (1.0 - alpha)
        out[i] = current
    return out


def rsi_wilder(values: list[float], period: int = RSI_PERIOD) -> list[float | None]:
    out: list[float | None] = [None] * len(values)
    if len(values) <= period:
        return out
    gains = [max(values[i] - values[i - 1], 0.0) for i in range(1, len(values))]
    losses = [max(values[i - 1] - values[i], 0.0) for i in range(1, len(values))]
    avg_gain = sum(gains[:period]) / period
    avg_loss = sum(losses[:period]) / period
    def value(g: float, l: float) -> float:
        if l == 0:
            return 100.0 if g > 0 else 50.0
        if g == 0:
            return 0.0
        return 100.0 - (100.0 / (1.0 + g / l))
    out[period] = value(avg_gain, avg_loss)
    for i in range(period + 1, len(values)):
        change_index = i - 1
        gain = gains[change_index]
        loss = losses[change_index]
        avg_gain = ((avg_gain * (period - 1)) + gain) / period
        avg_loss = ((avg_loss * (period - 1)) + loss) / period
        out[i] = value(avg_gain, avg_loss)
    return out


def confirmed_pivots(candles: list[dict[str, Any]], side: str) -> list[int]:
    """Return pivot indices only after RIGHT bars exist; ties are not pivots."""
    key = "low" if side == "low" else "high"
    found = []
    for i in range(LEFT, len(candles) - RIGHT):
        window = [float(c[key]) for c in candles[i - LEFT:i + RIGHT + 1]]
        point = float(candles[i][key])
        if side == "low" and point == min(window) and window.count(point) == 1:
            found.append(i)
        if side == "high" and point == max(window) and window.count(point) == 1:
            found.append(i)
    return found


def validate_payload(payload: dict[str, Any]) -> tuple[str, list[dict[str, Any]]]:
    symbol = str(payload.get("symbol", "UNKNOWN")).strip().upper()
    raw = payload.get("candles")
    if not isinstance(raw, list) or len(raw) < 40:
        raise ValueError("At least 40 closed candles are required for EMA/RSI warm-up and pivot confirmation.")
    candles = []
    for n, item in enumerate(raw):
        if not isinstance(item, dict):
            raise ValueError(f"candle {n} must be an object")
        try:
            row = {k: float(item[k]) for k in ("open", "high", "low", "close")}
            row["time"] = str(item.get("time", n))
        except (KeyError, TypeError, ValueError):
            raise ValueError(f"candle {n} needs numeric open/high/low/close")
        if row["high"] < max(row["open"], row["close"], row["low"]) or row["low"] > min(row["open"], row["close"], row["high"]):
            raise ValueError(f"candle {n} has inconsistent OHLC values")
        candles.append(row)
    return symbol, candles


def analyze(payload: dict[str, Any]) -> dict[str, Any]:
    symbol, candles = validate_payload(payload)
    closes = [c["close"] for c in candles]
    ema5 = ema(closes, EMA_PERIOD)
    rsi14 = rsi_wilder(closes, RSI_PERIOD)
    last = len(candles) - 1
    # The latest candle is treated as closed. A pivot becomes knowable exactly
    # on its second right-hand candle, so no future candle data is used.
    lows = [i for i in confirmed_pivots(candles, "low") if i + RIGHT == last]
    highs = [i for i in confirmed_pivots(candles, "high") if i + RIGHT == last]

    result: dict[str, Any] = {
        "signal": "NONE",
        "symbol": symbol,
        "timeframe": TIMEFRAME,
        "status": "NO_CONFIRMED_SETUP",
        "reason": "No newly confirmed 2-left/2-right hidden-divergence pivot with EMA5 close confirmation.",
    }
    if ema5[last] is None or rsi14[last] is None:
        result["reason"] = "Not enough data to calculate EMA5 and RSI14."
        return result

    # Compare the two latest confirmed price pivots of the same type.
    low_pivots = confirmed_pivots(candles, "low")
    high_pivots = confirmed_pivots(candles, "high")

    if lows and len(low_pivots) >= 2:
        p1, p2 = low_pivots[-2], low_pivots[-1]
        if p2 == lows[0] and rsi14[p1] is not None and rsi14[p2] is not None:
            bullish_hidden = candles[p2]["low"] > candles[p1]["low"] and rsi14[p2] < rsi14[p1]
            bullish_close = closes[last] > float(ema5[last]) and closes[last] > candles[last]["open"]
            if bullish_hidden and bullish_close:
                sig = Signal("BUY", symbol, TIMEFRAME, candles[last]["time"], closes[last],
                             float(ema5[last]), float(rsi14[last]), candles[p2]["time"],
                             candles[p2]["low"], float(rsi14[p2]), candles[p2]["low"])
                return asdict(sig)

    if highs and len(high_pivots) >= 2:
        p1, p2 = high_pivots[-2], high_pivots[-1]
        if p2 == highs[0] and rsi14[p1] is not None and rsi14[p2] is not None:
            bearish_hidden = candles[p2]["high"] < candles[p1]["high"] and rsi14[p2] > rsi14[p1]
            bearish_close = closes[last] < float(ema5[last]) and closes[last] < candles[last]["open"]
            if bearish_hidden and bearish_close:
                sig = Signal("SELL", symbol, TIMEFRAME, candles[last]["time"], closes[last],
                             float(ema5[last]), float(rsi14[last]), candles[p2]["time"],
                             candles[p2]["high"], float(rsi14[p2]), candles[p2]["high"])
                return asdict(sig)
    return result


def main() -> None:
    try:
        payload = json.load(sys.stdin)
        print(json.dumps(analyze(payload), indent=2))
    except Exception as exc:
        print(json.dumps({"error": str(exc), "status": "REJECTED"}))
        raise SystemExit(2)


if __name__ == "__main__":
    main()
