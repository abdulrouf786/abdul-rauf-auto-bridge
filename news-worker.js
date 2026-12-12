/**
 * Abdul Rauf News Calendar Worker
 * Demo-only news feed adapter. It does NOT place broker orders.
 *
 * Deploy as a Cloudflare Worker, then GET /news.
 * Source: Forex Factory weekly JSON calendar.
 */
const CALENDAR_URL = "https://nfs.faireconomy.media/ff_calendar_thisweek.json";
const PAIRS = {
  USD: ["EURUSD", "GBPUSD", "USDJPY", "AUDUSD", "USDCAD", "USDCHF"],
  EUR: ["EURUSD"],
  GBP: ["GBPUSD"],
  JPY: ["USDJPY"],
  AUD: ["AUDUSD"],
  CAD: ["USDCAD"],
  CHF: ["USDCHF"]
};

function cors(extra = {}) {
  return {
    "Access-Control-Allow-Origin": "*",
    "Access-Control-Allow-Methods": "GET, OPTIONS",
    "Access-Control-Allow-Headers": "Content-Type",
    "Cache-Control": "no-store",
    ...extra
  };
}

function impactClass(value) {
  const v = String(value || "").toLowerCase();
  if (v.includes("high") || v.includes("red")) return "RED";
  if (v.includes("medium") || v.includes("orange")) return "ORANGE";
  if (v.includes("low") || v.includes("yellow")) return "YELLOW";
  return "UNKNOWN";
}

function parseEventTime(event) {
  const raw = event.date || event.datetime || event.time;
  if (!raw) return null;
  const d = new Date(raw);
  return Number.isNaN(d.getTime()) ? null : d;
}

function pakistanTime(iso) {
  return new Intl.DateTimeFormat("en-GB", {
    timeZone: "Asia/Karachi",
    year: "numeric", month: "2-digit", day: "2-digit",
    hour: "2-digit", minute: "2-digit", hour12: false
  }).format(new Date(iso));
}

export default {
  async fetch(request) {
    const url = new URL(request.url);
    if (request.method === "OPTIONS") {
      return new Response(null, { status: 204, headers: cors() });
    }
    if (request.method !== "GET") {
      return Response.json({ ok: false, error: "GET only" }, { status: 405, headers: cors() });
    }
    if (url.pathname === "/health") {
      return Response.json({
        ok: true,
        service: "Abdul Rauf News Calendar",
        mode: "demo-only",
        trading: "disabled"
      }, { headers: cors() });
    }
    if (url.pathname !== "/news") {
      return Response.json({ ok: false, error: "Use /health or /news" }, { status: 404, headers: cors() });
    }

    try {
      const response = await fetch(CALENDAR_URL, {
        headers: { "Accept": "application/json", "User-Agent": "AbdulRaufNewsCalendar/1.0" },
        cf: { cacheTtl: 60, cacheEverything: true }
      });
      if (!response.ok) throw new Error("Calendar source HTTP " + response.status);
      const raw = await response.json();
      if (!Array.isArray(raw)) throw new Error("Unexpected calendar format");

      const events = raw.map((event) => {
        const d = parseEventTime(event);
        const currency = String(event.country || event.currency || "").toUpperCase();
        const impact = impactClass(event.impact);
        const pairs = PAIRS[currency] || [];
        return {
          title: event.title || "Economic event",
          currency,
          impact,
          sourceImpact: event.impact || "Unknown",
          utcTime: d ? d.toISOString() : null,
          pakistanTime: d ? pakistanTime(d.toISOString()) : null,
          pairs,
          eligible: (impact === "ORANGE" || impact === "YELLOW") && pairs.length > 0,
          source: "Forex Factory"
        };
      }).filter(e => e.utcTime && e.eligible)
        .sort((a, b) => Date.parse(a.utcTime) - Date.parse(b.utcTime));

      return Response.json({
        ok: true,
        service: "Abdul Rauf News Calendar",
        mode: "demo-only",
        trading: "disabled",
        rule: "No eligible news means no trade; RED/high-impact events are excluded.",
        refreshedAt: new Date().toISOString(),
        count: events.length,
        events
      }, { headers: cors({ "Content-Type": "application/json; charset=utf-8" }) });
    } catch (error) {
      return Response.json({
        ok: false,
        service: "Abdul Rauf News Calendar",
        trading: "disabled",
        error: String(error.message || error),
        safeMode: "No news data means no trading."
      }, { status: 503, headers: cors() });
    }
  }
};
