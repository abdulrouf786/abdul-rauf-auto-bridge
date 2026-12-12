// Abdul Rauf News Trading Bot - separate demo-only cBot.
// Does not modify ICT Baba Scanner. ShowMyTrades free calendar, no API key.
// M1 entries only, 5 min before / 15 min after eligible news.
// High impact (RED) blocked; medium/low (ORANGE/YELLOW) allowed.
// No valid calendar feed or no eligible news = no trades.

using System;
using System.Collections.Generic;
using System.Linq;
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

        private const string CalendarSocket = "ws://showmytrades.com:25345/";
        private const string BotLabel = "AR-NEWS-M1-DEMO";
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private readonly List<NewsEvent> _events = new List<NewsEvent>();
        private readonly Dictionary<string, Bars> _bars = new Dictionary<string, Bars>();
        private readonly Dictionary<string, DateTime> _lastBar = new Dictionary<string, DateTime>();
        private WebSocketClient _ws;
        private bool _calendarReady;
        private bool _received;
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
            CloseSocket();
        }

        private void DownloadCalendar()
        {
            _nextCalendarRefresh = Server.TimeInUtc.AddMinutes(15);
            try
            {
                CloseSocket();
                _received = false;
                _ws = new WebSocketClient(new WebSocketClientOptions { Timeout = TimeSpan.FromSeconds(15) });
                _ws.Connected += OnConnected;
                _ws.TextReceived += OnText;
                _ws.Disconnected += OnDisconnected;
                _ws.Connect(new Uri(CalendarSocket));
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar connection failed; trading disabled: {0}", ex.Message);
            }
        }

        private void OnConnected(WebSocketClientConnectedEventArgs args)
        {
            try
            {
                _ws.Send("currency=USD,EUR,GBP,JPY,AUD,CAD,CHF&impact=all&days=2&format=csv");
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar request failed: {0}", ex.Message);
            }
        }

        private void OnText(WebSocketClientTextReceivedEventArgs args)
        {
            _received = true;
            if (string.IsNullOrEmpty(args.Text) || args.Text.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            {
                _calendarReady = false;
                Print("Calendar error; trading disabled: {0}", args.Text);
                CloseSocket();
                return;
            }

            try
            {
                List<NewsEvent> fresh = ParseCsv(args.Text);
                _events.Clear();
                _events.AddRange(fresh);
                _calendarReady = true;
                Print("Calendar updated: {0} eligible YELLOW/ORANGE events loaded.", _events.Count);
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar parse failed; trading disabled: {0}", ex.Message);
            }
            CloseSocket();
        }

        private void OnDisconnected(WebSocketClientDisconnectEventArgs args)
        {
            if (!_received)
            {
                _calendarReady = false;
                Print("Calendar disconnected without data; trading disabled.");
            }
        }

        private List<NewsEvent> ParseCsv(string csv)
        {
            List<NewsEvent> parsed = new List<NewsEvent>();
            bool header = false;
            bool serverClock = false;

            foreach (string raw in csv.Split('\n'))
            {
                string line = raw.TrimEnd('\r').Trim();
                if (line.Length == 0)
                    continue;
                if (line.StartsWith("ts,", StringComparison.OrdinalIgnoreCase))
                {
                    header = true;
                    continue;
                }
                if (line.StartsWith("# server_time=", StringComparison.Ordinal))
                {
                    serverClock = true;
                    continue;
                }

                string[] f = line.Split(',');
                if (f.Length < 8)
                    continue;
                long unix;
                if (!long.TryParse(f[0], out unix) || unix <= 0)
                    continue;

                string currency = f[2].Trim().ToUpperInvariant();
                string impact = f[3].Trim().ToLowerInvariant();
                if ((impact != "medium" && impact != "low") || !SupportedCurrency(currency))
                    continue; // high=RED and all unknown/holiday levels are blocked

                parsed.Add(new NewsEvent
                {
                    Utc = Epoch.AddSeconds(unix),
                    Currency = currency,
                    Impact = impact,
                    Title = TitleAfterSevenCommas(line)
                });
            }

            if (!header || !serverClock)
                throw new Exception("CSV header or server clock marker missing.");
            return parsed;
        }

        private static string TitleAfterSevenCommas(string line)
        {
            int pos = -1;
            for (int i = 0; i < 7; i++)
            {
                pos = line.IndexOf(',', pos + 1);
                if (pos < 0)
                    return "";
            }
            string title = line.Substring(pos + 1).Trim();
            if (title.Length >= 2 && title[0] == '"' && title[title.Length - 1] == '"')
                title = title.Substring(1, title.Length - 2).Replace("\"\"", "\"");
            return title;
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