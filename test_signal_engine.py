import unittest
from signal_engine import ema, rsi_wilder, confirmed_pivots, validate_payload


class SignalEngineTests(unittest.TestCase):
    def test_ema_returns_none_until_seed(self):
        result = ema([1, 2, 3, 4, 5, 6], 5)
        self.assertEqual(result[:4], [None] * 4)
        self.assertEqual(result[4], 3.0)
        self.assertIsNotNone(result[5])

    def test_rsi_wilder_range(self):
        values = [100 + i for i in range(30)]
        result = rsi_wilder(values, 14)
        self.assertIsNone(result[13])
        self.assertEqual(result[14], 100.0)

    def test_two_left_two_right_pivot(self):
        lows = [5, 4, 3, 4, 5, 6, 7]
        candles = [{"low": x, "high": x + 2} for x in lows]
        self.assertEqual(confirmed_pivots(candles, "low"), [2])

    def test_payload_requires_warmup(self):
        with self.assertRaises(ValueError):
            validate_payload({"symbol": "XAUUSD", "candles": []})


if __name__ == "__main__":
    unittest.main()
