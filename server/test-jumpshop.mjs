// Local test for the Jump Shop boards (in-memory Postgres). node test-jumpshop.mjs
import { PGlite } from "@electric-sql/pglite";
import { initJumpshop, jumpshopHttp } from "./jumpshop.js";
const lite = new PGlite();
await initJumpshop({ query: (q, p) => (p ? lite.query(q, p) : lite.exec(q).then((r) => r[r.length - 1] || { rows: [] })) });
const sent = [];
const call = async (method, path, body, ip = "1.1.1." + Math.random()) => {
  let out;
  const req = { method, headers: {}, socket: { remoteAddress: ip }, [Symbol.asyncIterator]: async function* () { if (body) yield JSON.stringify(body); } };
  await jumpshopHttp(req, {}, new URL("http://x" + path), {
    send: (_r, code, b) => { out = { code, ...b }; }, readJson: async (r) => { let s = ""; for await (const c of r) s += c; return JSON.parse(s || "{}"); },
    cleanName: (n) => (String(n || "").length >= 2 && !/fuck/i.test(n) ? String(n).toUpperCase().slice(0, 12) : null), ipOf: (r) => r.socket.remoteAddress, broadcast: (m) => sent.push(m),
  });
  return out;
};
const ok = (c, m) => { if (!c) { console.error("FAIL", m); process.exitCode = 1; } else console.log("ok  ", m); };
const { token } = await call("POST", "/api/jumpshop/run");
ok(token, "run token");
let r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 3, perfect: 2, garage: 5, fixed: 9 });
ok(r.code === 200 && r.boards.streak.day.rank === 1 && r.boards.garage.all.best === 5, "first submit ranks #1");
r = await call("POST", "/api/jumpshop/submit", { token, player: "bbbbbbbb22", name: "TURBO", streak: 2, perfect: 1, garage: 5, fixed: 20 });
ok(r.boards.streak.day.rank === 2 && r.boards.garage.all.rank === 1, "second player: #2 streak, wins garage tie on cars fixed");
r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 1, perfect: 0, garage: 5, fixed: 10 });
ok(r.boards.streak.day.best === 3, "a lower score keeps the best");
r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 500, perfect: 0, garage: 5, fixed: 10 });
ok(r.code === 400 && r.error === "implausible", "streak faster than the clock is rejected");
r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 1, garage: 99 });
ok(r.code === 400, "garage over the cap is rejected");
r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "fuck", streak: 1 });
ok(r.code === 400 && r.error === "bad name", "bad name is rejected");
r = await call("POST", "/api/jumpshop/submit", { token: "nope", player: "aaaaaaaa11", name: "NITRO FOX", streak: 1 });
ok(r.code === 400 && r.error === "invalid run", "unknown token is rejected");
await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 1 }, "9.9.9.9");
r = await call("POST", "/api/jumpshop/submit", { token, player: "aaaaaaaa11", name: "NITRO FOX", streak: 1 }, "9.9.9.9");
ok(r.code === 429, "same IP within 3 s is throttled");
r = await call("GET", "/api/jumpshop/board?board=streak&period=day&player=bbbbbbbb22");
ok(r.top.length === 2 && r.top[0].name === "NITRO FOX" && r.top[1].me === true && r.me.rank === 2 && r.total === 2, "board lists top and marks me");
r = await call("GET", "/api/jumpshop/board?board=garage&period=day");
ok(r.period === "all" && r.top[0].name === "TURBO" && r.top[0].extra === 20, "garage is all-time only, tie-broken by cars fixed");
r = await call("GET", "/api/jumpshop/feed");
ok(r.items.length >= 2 && sent.length >= 2, "rank moves reach the ticker and live feed");
console.log(JSON.stringify(r.items.slice(-3)));
