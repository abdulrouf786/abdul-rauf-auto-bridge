// Abdul Rauf News Trading Bot
// Separate cBot source. Does not modify ICT Baba Scanner.
// Calendar: ShowMyTrades public economic calendar (free, no API key).
// DEMO ONLY: the bot stops itself on a live account.
//
// Attach to any chart in cTrader. It scans the six configured FX symbols
// using M1 bars. Entries are allowed only from 5 minutes before to
// 15 minutes after a YELLOW/ORANGE (low/medium) event.
// RED (high) events are ignored. No valid news feed = no trades.

using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;

namespace cAlgo.Robots
{
    [Robot(TimeZone = TimeZones.UTC, AccessRights = AccessRights.None)]
    public class AbdulRaufNewsTradingBot : Robot
    {
        [Parameter("Symbols (comma separated)", DefaultValue = "EURUSD,GBPUSD,USDJPY,AUDUSD,USDCAD,USDCHF")]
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
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<NewsEvent> _events = new List<NewsEvent>();
        private readonly Dictionary<string, Bars> _barsBySymbol = new Dictionary<string, Bars>();
        private readonly Dictionary<string, DateTime> _lastProcessedBar = new Dictionary<string, DateTime>();
        private WebSocketClient _socket;
        private bool _calendarReady;
        private bool _socketReceived;

        private class NewsEvent
        {
            public DateTime TimeUtc;
            public string Currency;
            public string Impact;
            public string Title;
        }

        protected override void OnStart()
        {
            if (Account.IsLive)
            {
                Print("SAFETY STOP: this cBot is DEMO-ONLY. Attach it to a demo account.");
                Stop();
                return;
            }

            string[] names = SymbolsToScan.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in names)
            {
                string name = raw.Trim().ToUpperInvariant();
                Symbol symbol = Symbols.GetSymbol(name);
                if (symbol == null)
                {
                    Print("Symbol not found: {0}. Check your broker's exact symbol name.", name);
                    continue;
                }

                Bars bars = MarketData.GetBars(TimeFrame.Minute, name);
                _barsBySymbol[name] = bars;
                _lastProcessedBar[name] = DateTime.MinValue;
                Print("M1 scan enabled: {0}", name);
            }

            if (_barsBySymbol.Count == 0)
            {
                Print("No valid symbols. Bot stopped.");
                Stop();
                return;
            }

            DownloadCalendar();
            Timer.Start(TimeSpan.FromSeconds(5));
            Print("News bot started in DEMO mode. Waiting for a valid calendar response.");
        }

        protected override void OnTimer()
        {
            // Fail closed: no calendar response means no trading.
            if (!_calendarReady)
                return;

            foreach (KeyValuePair<string, Bars> item in _barsBySymbol)
                ScanSymbol(item.Key, item.Value);
        }

        protected override void OnStop()
        {
            CloseSocket();
        }

        private void DownloadCalendar()
        {
            try
            {
                CloseSocket();
                _socketReceived = false;
                _socket = new WebSocketClient(new WebSocketClientOptions { Timeout = TimeSpan.FromSeconds(15) });
                _socket.Connected += OnSocketConnected;
                _socket.TextReceived += OnSocketText;
                _socket.Disconnected += OnSocketDisconnected;
                _socket.Connect(new Uri(CalendarSocket));
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar connection failed. Trading disabled: {0}", ex.Message);
            }
        }

        private void OnSocketConnected(WebSocketClientConnectedEventArgs args)
        {
            try
            {
                // all = request every impact level; high is explicitly filtered out below.
                _socket.Send("currency=USD,EUR,GBP,JPY,AUD,CAD,CHF&impact=all&days=2&format=csv");
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar request failed. Trading disabled: {0}", ex.Message);
            }
        }

        private void OnSocketText(WebSocketClientTextReceivedEventArgs args)
        {
            _socketReceived = true;
            if (args.Text == null || args.Text.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            {
                _calendarReady = false;
                Print("Calendar returned an error. Trading disabled: {0}", args.Text);
                CloseSocket();
                return;
            }

            try
            {
                List<NewsEvent> parsed = ParseCalendar(args.Text);
                // A successful but empty calendar is valid: it means there is no news window.
                _events.Clear();
                _events.AddRange(parsed);
                _calendarReady = true;
                Print("ShowMyTrades calendar loaded: {0} events. High impact is blocked; medium/low allowed.", _events.Count);
            }
            catch (Exception ex)
            {
                _calendarReady = false;
                Print("Calendar parsing failed. Trading disabled: {0}", ex.Message);
            }

            CloseSocket();
        }

        private void OnSocketDisconnected(WebSocketClientDisconnectEventArgs args)
        {
            if (!_socketReceived)
            {
                _calendarReady = false;
                Print("Calendar socket disconnected without data. Trading disabled until next successful refresh.");
            }
        }

        private List<NewsEvent> ParseCalendar(string csv)
        {
            List<NewsEvent> result = new List<NewsEvent>();
            bool sawHeader = false;
            bool sawServerClock = false;

            foreach (string raw in csv.Split('\n'))
            {
                string line = raw.TrimEnd('\r').Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith("ts,", StringComparison.OrdinalIgnoreCase))
                {
                    sawHeader = true;
                    continue;
                }

                if (line.StartsWith("# server_time=", StringComparison.Ordinal))
                {
                    sawServerClock = true;
                    continue;
                }

                string[] fields = line.Split(',');
                if (fields.Length < 8)
                    continue;

                long unix;
                if (!long.TryParse(fields[0], out unix) || unix <= 0)
                    continue;

                string currency = fields[2].Trim().ToUpperInvariant();
                string impact = fields[3].Trim().ToLowerInvariant();
                if (impact != "medium" && impact != "low")
                    continue; // high = RED (blocked); holidays/unknown blocked too.

                if (!IsSupportedCurrency(currency))
                    continue;

                string title = TitleAfterSevenCommas(line);
                result.Add(new NewsEvent
                {
                    TimeUtc = UnixEpoch.AddSeconds(unix),
                    Currency = currency,
                    Impact = impact,
                    Title = title
                });
            }

            if (!sawHeader || !sawServerClock)
                throw new Exception("CSV header or server clock marker missing; feed is not trusted.");

            return result;
        }

        private static string TitleAfterSevenCommas(string line)
        {
            int position = -1;
            for (int i = 0; i < 7; i++)
            {
                position = line.IndexOf(',', position + 1);
                if (position < 0)
                    return "";
            }

            string title = line.Substring(position + 1).Trim();
            if (title.Length >= 2 && title[0] == '"' && title[title.Length - 1] == '"')
                title = title.Substring(1, title.Length - 2).Replace("""", """);
            return title;
        }

        private static bool IsSupportedCurrency(string currency)
        {
            return currency == "USD" || currency == "EUR" || currency == "GBP" ||
                   currency == "JPY" || currency == "AUD" || currency == "CAD" || currency == "CHF";
        }

        private bool IsEligibleNewsNow(string symbolName, out string reason)
        {
            reason = null;
            DateTime now = Server.TimeInUtc;
            string baseCurrency = symbolName.Substring(0, 3);
            string quoteCurrency = symbolName.Substring(3, 3);

            foreach (NewsEvent e in _events)
            {
                if (e.Currency != baseCurrency && e.Currency != quoteCurrency)
                    continue;

                if (now >= e.TimeUtc.AddMinutes(-MinutesBefore) &&
                    now <= e.TimeUtc.AddMinutes(MinutesAfter))
                {
                    reason = e.Currency + " " + e.Impact.ToUpperInvariant() + ": " + e.Title;
                    return true;
                }
            }

            return false;
        }

        private void ScanSymbol(string symbolName, Bars bars)
        {
            if (bars == null || bars.Count < 8)
                return;

            string newsReason;
            if (!IsEligibleNewsNow(symbolName, out newsReason))
                return; // No qualifying YELLOW/ORANGE event = absolutely no trade.

            DateTime closedBarTime = bars.Last(1).OpenTime;
            if (_lastProcessedBar[symbolName] == closedBarTime)
                return;

            _lastProcessedBar[symbolName] = closedBarTime;

            if (OnePositionPerSymbol && Positions.Any(p => p.SymbolName == symbolName && p.Label == BotLabel))
                return;

            TradeType? direction = GetM1Confirmation(bars);
            if (!direction.HasValue)
                return;

            Symbol symbol = Symbols.GetSymbol(symbolName);
            if (symbol == null)
                return;

            // cTrader points are represented here as TickSize increments.
            // Convert point distances to the pip values required by ExecuteMarketOrder.
            double slPips = (StopLossPoints * symbol.TickSize) / symbol.PipSize;
            double tpPips = (TakeProfitPoints * symbol.TickSize) / symbol.PipSize;

            double volume = symbol.NormalizeVolumeInUnits(VolumeInUnits, RoundingMode.Down);
            if (volume < symbol.VolumeInUnitsMin)
            {
                Print("{0}: volume below broker minimum; no order.", symbolName);
                return;
            }

            TradeResult trade = ExecuteMarketOrder(direction.Value, symbolName, volume, BotLabel, slPips, tpPips);
            if (trade.IsSuccessful)
                Print("DEMO ENTRY {0} {1} | News: {2} | SL {3} points / TP {4} points",
                    direction.Value, symbolName, newsReason, StopLossPoints, TakeProfitPoints);
            else
                Print("Order failed {0}: {1}", symbolName, trade.Error);
        }

        // M1 confirmation: ANY ONE of liquidity sweep, 3-candle FVG, or short-term MSS.
        // This is intentionally permissive, not a multi-filter confluence system.
        private TradeType? GetM1Confirmation(Bars b)
        {
            Bar last = b.Last(1);       // most recently closed M1 candle
            Bar previous = b.Last(2);
            Bar third = b.Last(3);
            Bar fourth = b.Last(4);
            Bar fifth = b.Last(5);

            double priorLow = Math.Min(Math.Min(previous.Low, third.Low), Math.Min(fourth.Low, fifth.Low));
            double priorHigh = Math.Max(Math.Max(previous.High, third.High), Math.Max(fourth.High, fifth.High));

            // Liquidity sweep: wick beyond recent range, then close back inside.
            bool bullishSweep = last.Low < priorLow && last.Close > priorLow;
            bool bearishSweep = last.High > priorHigh && last.Close < priorHigh;

            // Three-candle fair value gap (simple M1 imbalance).
            bool bullishFvg = last.Low > third.High;
            bool bearishFvg = last.High < third.Low;

            // Small market-structure shift: close breaks the preceding 3-bar swing.
            double priorThreeHigh = Math.Max(previous.High, Math.Max(third.High, fourth.High));
            double priorThreeLow = Math.Min(previous.Low, Math.Min(third.Low, fourth.Low));
            bool bullishMss = last.Close > priorThreeHigh && last.Close > last.Open;
            bool bearishMss = last.Close < priorThreeLow && last.Close < last.Open;

            bool buy = bullishSweep || bullishFvg || bullishMss;
            bool sell = bearishSweep || bearishFvg || bearishMss;

            if (buy && !sell)
                return TradeType.Buy;
            if (sell && !buy)
                return TradeType.Sell;

            // If opposite confirmations collide on the same candle, stay out.
            return null;
        }

        private void CloseSocket()
        {
            WebSocketClient ws = _socket;
            _socket = null;
            if (ws == null)
                return;

            try
            {
                ws.Connected -= OnSocketConnected;
                ws.TextReceived -= OnSocketText;
                ws.Disconnected -= OnSocketDisconnected;
            }
            catch { }

            try
            {
                if (ws.State == WebSocketClientState.Open)
                    ws.Close(WebSocketClientCloseStatus.NormalClosure, "calendar response received");
            }
            catch { }

            try { ws.Dispose(); }
            catch { }
        }
    }
}
