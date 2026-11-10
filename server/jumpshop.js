// JUMP SHOP leaderboards.
//   STREAK   most cars launched in a row before the 15 s streak timer runs out   (today + all time)
//   PERFECTS most PERFECT nitro launches in a row                                (today + all time)
//   GARAGE   cars collected, cars fixed as the tie-break                          (all time)
//
//   POST /api/jumpshop/run     -> { token, day }               (one per play session, reusable, 8 h)
//   POST /api/jumpshop/submit  { token, player, name, streak, perfect, garage, fixed }
//                              -> { day, boards: { streak: { day: {rank,best,total}, all: {...} }, ... } }
//   GET  /api/jumpshop/board   ?board=streak|perfect|garage&period=day|all&player=<id>
//                              -> { board, period, day, total, top: [{name, score, extra, me}], me: {rank, score} | null }
//   GET  /api/jumpshop/feed    -> { items: [{ id, name, board, score, rank }] }   recent top-10 moves today
import crypto from "node:crypto";

const BOARDS = ["streak", "perfect", "garage"];
const DAILY = ["streak", "perfect"];
const GARAGE_MAX = 60;           // the game has 48 cars + paint jobs; a little headroom for new cars
const LAUNCH_S = 1.0;            // no car can be repaired and launched faster than this
let db = null;
const runs = new Map();          // token -> { start }
const lastSubmit = new Map();    // ip -> ms
const feed = [];                 // newest last
let feedId = 0;

const today = () => { const d = new Date(); return d.getUTCFullYear() * 10000 + (d.getUTCMonth() + 1) * 100 + d.getUTCDate(); };
const int = (v, max) => { const n = Math.floor(Number(v)); return Number.isFinite(n) ? Math.max(0, Math.min(max, n)) : 0; };

export async function initJumpshop(pool) {
  db = pool;
  await db.query(`
    CREATE TABLE IF NOT EXISTS jumpshop_scores (
      player TEXT NOT NULL,
      name   TEXT NOT NULL,
      board  TEXT NOT NULL,
      day    INTEGER NOT NULL,          -- 0 for all time
      score  INTEGER NOT NULL,
      extra  INTEGER NOT NULL DEFAULT 0, -- garage: cars fixed
      at     TIMESTAMPTZ NOT NULL DEFAULT now(),
      PRIMARY KEY (player, board, day)
    );
    CREATE INDEX IF NOT EXISTS jumpshop_board ON jumpshop_scores (board, day, score DESC, extra DESC, at ASC);
  `);
  setInterval(() => {
    const cut = Date.now() - 8 * 3600e3;
    for (const [k, v] of runs) if (v.start < cut) runs.delete(k);
    for (const [k, v] of lastSubmit) if (v < Date.now() - 60e3) lastSubmit.delete(k);
  }, 600e3).unref();
}

const ORDER = "ORDER BY score DESC, extra DESC, at ASC";

async function top(board, day, player, limit) {
  const r = await db.query(`SELECT name, score, extra, player = $3 AS me FROM jumpshop_scores WHERE board=$1 AND day=$2 ${ORDER} LIMIT $4`, [board, day, player || "", limit]);
  return r.rows;
}

async function rankOf(board, day, player) {
  const r = await db.query(
    `SELECT s.score, s.extra, (SELECT COUNT(*)::int + 1 FROM jumpshop_scores o WHERE o.board=$1 AND o.day=$2
        AND (o.score > s.score OR (o.score = s.score AND o.extra > s.extra) OR (o.score = s.score AND o.extra = s.extra AND o.at < s.at))) AS rank
     FROM jumpshop_scores s WHERE s.board=$1 AND s.day=$2 AND s.player=$3`, [board, day, player]);
  return r.rows[0] || null;
}

async function totalOf(board, day) {
  const r = await db.query("SELECT COUNT(*)::int AS n FROM jumpshop_scores WHERE board=$1 AND day=$2", [board, day]);
  return r.rows[0].n;
}

// keep the best score; the name follows the player's latest choice
async function upsert(player, name, board, day, score, extra) {
  await db.query(
    `INSERT INTO jumpshop_scores (player, name, board, day, score, extra) VALUES ($1,$2,$3,$4,$5,$6)
     ON CONFLICT (player, board, day) DO UPDATE SET
       name = EXCLUDED.name,
       at = CASE WHEN EXCLUDED.score > jumpshop_scores.score OR (EXCLUDED.score = jumpshop_scores.score AND EXCLUDED.extra > jumpshop_scores.extra) THEN now() ELSE jumpshop_scores.at END,
       score = GREATEST(jumpshop_scores.score, EXCLUDED.score),
       extra = GREATEST(jumpshop_scores.extra, EXCLUDED.extra)`,
    [player, name, board, day, score, extra]);
}

function pushFeed(name, board, score, rank) {
  feed.push({ id: ++feedId, name, board, score, rank, day: today() });
  while (feed.length > 20) feed.shift();
}

export async function jumpshopHttp(req, res, url, { send, readJson, cleanName, ipOf, broadcast }) {
  const p = url.pathname;
  if (!p.startsWith("/api/jumpshop/")) return false;

  if (p === "/api/jumpshop/run" && req.method === "POST") {
    const token = crypto.randomBytes(16).toString("hex");
    runs.set(token, { start: Date.now() });
    send(res, 200, { token, day: today() });
    return true;
  }

  if (p === "/api/jumpshop/board" && req.method === "GET") {
    const board = BOARDS.includes(url.searchParams.get("board")) ? url.searchParams.get("board") : "streak";
    const period = DAILY.includes(board) && url.searchParams.get("period") === "day" ? "day" : "all";
    const day = period === "day" ? today() : 0;
    const player = String(url.searchParams.get("player") || "").replace(/[^a-f0-9-]/gi, "").slice(0, 40);
    const limit = Math.min(50, Number(url.searchParams.get("limit")) || 10);
    const me = player.length >= 8 ? await rankOf(board, day, player) : null;
    send(res, 200, { board, period, day, total: await totalOf(board, day), top: await top(board, day, player, limit), me: me && { rank: me.rank, score: me.score, extra: me.extra } });
    return true;
  }

  if (p === "/api/jumpshop/feed" && req.method === "GET") {
    const d = today();
    send(res, 200, { items: feed.filter((f) => f.day === d).slice(-8) });
    return true;
  }

  if (p === "/api/jumpshop/submit" && req.method === "POST") {
    const ip = ipOf(req);
    if (Date.now() - (lastSubmit.get(ip) || 0) < 3000) { send(res, 429, { error: "slow down" }); return true; }
    lastSubmit.set(ip, Date.now());
    const b = await readJson(req);
    const run = runs.get(b.token);
    if (!run) { send(res, 400, { error: "invalid run" }); return true; }
    const name = cleanName(b.name);
    if (!name) { send(res, 400, { error: "bad name" }); return true; }
    const player = String(b.player || "").replace(/[^a-f0-9-]/gi, "").slice(0, 40);
    if (player.length < 8) { send(res, 400, { error: "bad player" }); return true; }

    // a streak (and so a perfect run) needs a launch for every step; the session clock caps both
    const secs = (Date.now() - run.start) / 1000;
    const cap = Math.floor(secs / LAUNCH_S) + 3;
    const streak = int(b.streak, 100000), perfect = int(b.perfect, 100000);
    if (streak > cap || perfect > cap) { send(res, 400, { error: "implausible" }); return true; }
    const garage = int(b.garage, 1000);
    if (garage > GARAGE_MAX) { send(res, 400, { error: "implausible" }); return true; }
    const fixed = int(b.fixed, 10000000);

    const d = today();
    const values = { streak, perfect, garage };
    const out = {};
    for (const board of BOARDS) {
      const v = values[board];
      const periods = DAILY.includes(board) ? [["day", d], ["all", 0]] : [["all", 0]];
      out[board] = {};
      for (const [period, day] of periods) {
        const before = await rankOf(board, day, player);
        if (v > 0 || (board === "garage" && fixed > 0)) await upsert(player, name, board, day, v, board === "garage" ? fixed : 0);
        const after = await rankOf(board, day, player);
        if (!after) { out[board][period] = null; continue; }
        out[board][period] = { rank: after.rank, best: after.score, total: await totalOf(board, day) };
        // a move into today's top 10 (or a new #1 all time) goes on the ticker
        const improved = !before || after.rank < before.rank;
        if (improved && v === after.score && ((period === "day" && after.rank <= 10) || (period === "all" && after.rank === 1))) {
          pushFeed(name, board, after.score, after.rank);
          broadcast({ type: "jumpshop", board, period, name, score: after.score, rank: after.rank });
        }
      }
    }
    send(res, 200, { day: d, boards: out });
    return true;
  }

  send(res, 404, { error: "not found" });
  return true;
}

export async function jumpshopRemove(names, prefix) {
  const r = await db.query("DELETE FROM jumpshop_scores WHERE name = ANY($1) OR ($2::text IS NOT NULL AND player LIKE $2)", [names, prefix]);
  return r.rowCount;
}
