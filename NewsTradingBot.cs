// Abdul Rauf News Trading Bot - separate demo-only cBot.
// Does not modify ICT Baba Scanner. Forex Factory weekly JSON export.
// M1 entries only, 5 min before / 15 min after eligible news.
// High impact (RED) blocked; medium/low (ORANGE/YELLOW) allowed.
// No valid calendar feed or no eligible news = no trades.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text.Json;
using cAlgo.API;
using cAlgo.API.Internals;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class AbdulRaufNewsTradingBot : Robot
    {
        [Parameter("Symbols", DefaultValue = "EURUSD,GBPUSD,USDJPY,AUDUSD,USDCAD,USDCHF")]
        public string SymbolsToScan { get; set; }
        [Parameter("Volume (units)", DefaultValue = 1000, MinValue = 1)]
        public int VolumeInUnits { get; set; }
        [Parameter("News minutes before", DefaultValue = 5, MinValue = 0)]
        public int MinutesBefore { get; set; }
        [Parameter("News minutes after", DefaultValue = 15, MinValue = 0)]
        public int MinutesAfter { get; set; }
        [Parameter("SL (cTrader points)", DefaultValue = 20, MinValue = 1)]
        public double StopLossPoints { get; set; }
        [Parameter("TP (cTrader points)", DefaultValue = 80, MinValue = 1)]
        public double TakeProfitPoints { get; set; }
        [Parameter("One position per symbol", DefaultValue = true)]
        public bool OnePositionPerSymbol { get; set; }

        private const string CalendarUrl = "https://nfs.faireconomy.media/ff_calendar_thisweek.json";
        private const string BotLabel = "AR-NEWS-M1-DEMO";
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private readonly List<NewsEvent> _events = new List<NewsEvent>();
        private readonly Dictionary<string, Bars> _bars = new Dictionary<string, Bars>();
        private readonly Dictionary<string, DateTime> _lastBar = new Dictionary<string, DateTime>();
        private bool _calendarReady;
        private DateTime _nextCalendarRefresh;

        private class NewsEvent
        {
            public DateTime Utc;
            public string Currency;
            public string Impact;
            public string Title;
        }

        protected override void OnStart()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: DEMO ONLY. This cBot will not run on a live account.");
                Stop();
                return;
            }

            foreach (string raw in SymbolsToScan.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = raw.Trim().ToUpperInvariant();
                if (Symbols.GetSymbol(name) == null)
                {
                    Print("Symbol not found: {0}. Use your broker's exact symbol name.", name);
                    continue;
                }
                _bars[name] = MarketData.GetBars(TimeFrame.Minute, name);
                _lastBar[name] = DateTime.MinValue;
                Print("M1 enabled: {0}", name);
            }

            if (_bars.Count == 0)
            {
                Print("No valid symbols. Bot stopped.");
                Stop();
                return;
            }

            DownloadCalendar();
            Timer.Start(TimeSpan.FromSeconds(5));
            Print("DEMO news bot started. Waiting for calendar data.");
        }

        protected override void OnTimer()
        {
            if (Server.TimeInUtc >= _nextCalendarRefresh)
            {
                _calendarReady = false;
                DownloadCalendar();
                return;
            }

            if (!_calendarReady)
                return; // fail closed

            foreach (KeyValuePair<string, Bars> item in _bars)
                Scan(item.Key, item.Value);
        }

        protected override void OnStop()
        {
            // No persistent network connection to close.
        }

        private void DownloadCalendar()
        {
            _calendarReady = false;
            _nextCalendarRefresh = Server.TimeInUtc.AddMinutes(15);

            try
            {
                // Forex Factory's public weekly JSON export. cTrader documents
                // Http.Get for Desktop/CLI; cTrader Cloud does not support HTTP requests.
                var response = Http.Get(CalendarUrl);
                if (!response.IsSuccessful || string.IsNullOrWhiteSpace(response.Body))
                {
                    Print("Forex Factory calendar request failed (HTTP {0}); trading disabled.", response.StatusCode);
                    return;
                }

                List<NewsEvent> fresh = ParseForexFactoryJson(response.Body);
                _events.Clear();
                _events.AddRange(fresh);
                _calendarReady = true;
                Print("Forex Factory calendar loaded: {0} YELLOW/ORANGE events. RED/high impact blocked.", _events.Count);
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Forex Factory calendar error; trading disabled: {0}", ex.Message);
            }
        }

        private List<NewsEvent> ParseForexFactoryJson(string json)
        {
            List<NewsEvent> parsed = new List<NewsEvent>();
            using (JsonDocument doc = JsonDocument.Parse(json))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    throw new Exception("Forex Factory response is not a JSON array.");

                foreach (JsonElement item in doc.RootElement.EnumerateArray())
                {
                    string currency = JsonString(item, "country").ToUpperInvariant();
                    string impact = JsonString(item, "impact").ToLowerInvariant();
                    string title = JsonString(item, "title");
                    string dateText = JsonString(item, "date");

                    // RED/high-impact events are deliberately excluded.
                    // Only ORANGE/medium and YELLOW/low are eligible.
                    if ((impact != "medium" && impact != "low") || !SupportedCurrency(currency))
                        continue;

                    DateTimeOffset eventTime;
                    if (!DateTimeOffset.TryParse(dateText, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out eventTime))
                        continue;

                    parsed.Add(new NewsEvent
                    {
                        Utc = eventTime.UtcDateTime,
                        Currency = currency,
                        Impact = impact,
                        Title = title
                    });
                }
            }
            return parsed;
        }

        private static string JsonString(JsonElement item, string property)
        {
            JsonElement value;
            return item.TryGetProperty(property, out value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? ""
                : "";
        }

        private static bool SupportedCurrency(string c)
        {
            return c == "USD" || c == "EUR" || c == "GBP" || c == "JPY" ||
                   c == "AUD" || c == "CAD" || c == "CHF";
        }

        private bool IsNewsWindow(string pair, out string reason)
        {
            reason = null;
            string baseCcy = pair.Substring(0, 3);
            string quoteCcy = pair.Substring(3, 3);
            DateTime now = Server.TimeInUtc;

            foreach (NewsEvent e in _events)
            {
                if (e.Currency != baseCcy && e.Currency != quoteCcy)
                    continue;
                if (now >= e.Utc.AddMinutes(-MinutesBefore) && now <= e.Utc.AddMinutes(MinutesAfter))
                {
                    reason = e.Currency + " " + e.Impact.ToUpperInvariant() + ": " + e.Title;
                    return true;
                }
            }
            return false;
        }

        private void Scan(string pair, Bars b)
        {
            if (b == null || b.Count < 8)
                return;

            string news;
            if (!IsNewsWindow(pair, out news))
                return; // absolutely no news, no trade

            DateTime closedTime = b.Last(1).OpenTime;
            if (_lastBar[pair] == closedTime)
                return;
            _lastBar[pair] = closedTime;

            if (OnePositionPerSymbol && Positions.Any(p => p.SymbolName == pair && p.Label == BotLabel))
                return;

            TradeType? side = M1Signal(b);
            if (!side.HasValue)
                return;

            Symbol symbol = Symbols.GetSymbol(pair);
            if (symbol == null)
                return;

            // 1 cTrader point = one TickSize increment. Convert point distance to pips.
            double slPips = StopLossPoints * symbol.TickSize / symbol.PipSize;
            double tpPips = TakeProfitPoints * symbol.TickSize / symbol.PipSize;
            double volume = symbol.NormalizeVolumeInUnits(VolumeInUnits, RoundingMode.Down);
            if (volume < symbol.VolumeInUnitsMin)
            {
                Print("{0}: volume below broker minimum.", pair);
                return;
            }

            TradeResult result = ExecuteMarketOrder(side.Value, pair, volume, BotLabel, slPips, tpPips);
            if (result.IsSuccessful)
                Print("DEMO {0} {1} | {2} | SL {3} points / TP {4} points",
                    side.Value, pair, news, StopLossPoints, TakeProfitPoints);
            else
                Print("Order error {0}: {1}", pair, result.Error);
        }

        // One lightweight M1 confirmation is enough: liquidity sweep OR FVG OR MSS OR OB displacement.
        private TradeType? M1Signal(Bars b)
        {
            Bar a = b.Last(1);
            Bar p = b.Last(2);
            Bar q = b.Last(3);
            Bar r = b.Last(4);
            Bar s = b.Last(5);

            double rangeLow = Math.Min(Math.Min(p.Low, q.Low), Math.Min(r.Low, s.Low));
            double rangeHigh = Math.Max(Math.Max(p.High, q.High), Math.Max(r.High, s.High));

            bool buySweep = a.Low < rangeLow && a.Close > rangeLow;
            bool sellSweep = a.High > rangeHigh && a.Close < rangeHigh;
            bool buyFvg = a.Low > q.High;
            bool sellFvg = a.High < q.Low;

            double swingHigh = Math.Max(p.High, Math.Max(q.High, r.High));
            double swingLow = Math.Min(p.Low, Math.Min(q.Low, r.Low));
            bool buyMss = a.Close > swingHigh && a.Close > a.Open;
            bool sellMss = a.Close < swingLow && a.Close < a.Open;

            // Simple order-block displacement: the latest closed candle closes
            // through the full range of the immediately preceding opposite candle.
            bool buyOb = p.Close < p.Open && a.Close > p.High;
            bool sellOb = p.Close > p.Open && a.Close < p.Low;

            bool buy = buySweep || buyFvg || buyMss || buyOb;
            bool sell = sellSweep || sellFvg || sellMss || sellOb;
            if (buy && !sell) return TradeType.Buy;
            if (sell && !buy) return TradeType.Sell;
            return null; // conflicting signals = no trade
        }

        private void CloseSocket()
        {
            WebSocketClient socket = _ws;
            _ws = null;
            if (socket == null)
                return;
            try
            {
                socket.Connected -= OnConnected;
                socket.TextReceived -= OnText;
                socket.Disconnected -= OnDisconnected;
            }
            catch { }
            try
            {
                if (socket.State == WebSocketClientState.Open)
                    socket.Close(WebSocketClientCloseStatus.NormalClosure, "calendar response received");
            }
            catch { }
            try { socket.Dispose(); }
            catch { }
        }
    }
}