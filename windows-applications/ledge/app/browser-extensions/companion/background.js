// Ledge Companion: passes download details to Ledge (through Ledge's native messaging host) and carries out
// Ledge's pause / resume / cancel / retry requests; and relays sign-in suggestions between pages and Ledge's
// Password Wallet. Nothing is sent anywhere else.
const HOST = "com.ledge.downloads";
let port = null;
let poll = null;

function browserName() {
  const brands = (navigator.userAgentData && navigator.userAgentData.brands || []).map(b => b.brand);
  if (brands.some(b => /Edge/i.test(b)) || /Edg\//.test(navigator.userAgent)) return "Edge";
  if (brands.some(b => /Chromium/i.test(b)) && !brands.some(b => /Google Chrome/i.test(b))) return "Chromium";
  return "Chrome";
}

function slim(d) {
  return {
    id: d.id, url: d.url, finalUrl: d.finalUrl || "", filename: d.filename || "", mime: d.mime || "",
    startTime: d.startTime || null, endTime: d.endTime || null, state: d.state, paused: !!d.paused, canResume: !!d.canResume,
    error: d.error || null, bytesReceived: d.bytesReceived || 0, totalBytes: d.totalBytes > 0 ? d.totalBytes : 0,
    exists: d.exists !== false, danger: d.danger || "safe",
  };
}

function send(msg) {
  if (!port) return;
  try { port.postMessage(msg); } catch (e) { port = null; }
}

async function status(running, error) {
  try { await chrome.storage.session.set({ ledge: running, error: error || "", at: Date.now() }); } catch (e) {}
}

async function snapshot() {
  const items = await chrome.downloads.search({ orderBy: ["-startTime"], limit: 300 });
  send({ type: "snapshot", browser: browserName(), items: items.map(slim) });
  if (items.some(d => d.state === "in_progress")) startPoll();
}

async function sendItem(id) {
  const [d] = await chrome.downloads.search({ id });
  if (d) send({ type: "item", browser: browserName(), item: slim(d) });
}

function startPoll() {
  if (poll) return;
  // the browser reports progress only when asked, so ask once a second while something is downloading
  poll = setInterval(async () => {
    const items = await chrome.downloads.search({ state: "in_progress" });
    for (const d of items) send({ type: "item", browser: browserName(), item: slim(d) });
    if (items.length === 0) { clearInterval(poll); poll = null; }
  }, 1000);
}

// ---- password suggestions: page script <-> Ledge. The page's origin is taken from the browser (sender), not the page.
let nextReq = 1;
const waiting = new Map();   // reqId -> reply function
const pendingSave = new Map(); // tabId -> {origin, username, password, at}

function ask(msg) {
  return new Promise(resolve => {
    if (!port) { resolve({ available: false, offline: true }); return; }
    const reqId = nextReq++;
    waiting.set(reqId, resolve);
    send(Object.assign({}, msg, { reqId }));
    setTimeout(() => { if (waiting.delete(reqId)) resolve({ available: false, timeout: true }); }, 8000);
  });
}

chrome.runtime.onMessage.addListener((m, sender, reply) => {
  if (!m || typeof m !== "object" || !m.autofill) return;
  const origin = sender.origin || (sender.url ? new URL(sender.url).origin : "");
  const tab = sender.tab ? sender.tab.id : -1;
  if (!/^https?:/.test(origin)) { reply({ available: false }); return; }
  switch (m.autofill) {
    case "query": ask({ type: "autofill-query", origin }).then(reply); return true;
    case "fill": ask({ type: "autofill-fill", origin, id: String(m.id || "") }).then(reply); return true;
    case "unlock": send({ type: "autofill-unlock", origin }); reply({ ok: true }); return;
    case "remember":   // a sign-in form was sent: keep it for the next page in this tab (10 minutes at most)
      pendingSave.set(tab, { origin, username: String(m.username || ""), password: String(m.password || ""), at: Date.now() });
      reply({ ok: true }); return;
    case "pending": {
      const p = pendingSave.get(tab);
      if (p && Date.now() - p.at < 600000 && p.origin === origin) reply({ origin: p.origin, username: p.username }); else reply(null);
      return;
    }
    case "save": {
      const p = pendingSave.get(tab); pendingSave.delete(tab);
      if (!p || p.origin !== origin) { reply({ result: "Nothing to save." }); return; }
      ask({ type: "autofill-save", origin, username: p.username, password: p.password }).then(reply); return true;
    }
    case "dismiss": pendingSave.delete(tab); reply({ ok: true }); return;
  }
});
chrome.tabs && chrome.tabs.onRemoved && chrome.tabs.onRemoved.addListener(t => pendingSave.delete(t));

async function run(m) {
  if (typeof m.type === "string" && m.type.startsWith("autofill-") && typeof m.reqId === "number") {
    const r = waiting.get(m.reqId);
    if (r) { waiting.delete(m.reqId); r(m); }
    return;
  }
  const id = m.id;
  switch (m.type) {
    case "ledge":
      await status(!!m.running, m.running ? "" : "Ledge isn't running.");
      if (m.running) await snapshot();
      return;
    case "pause": await chrome.downloads.pause(id); break;
    case "resume": await chrome.downloads.resume(id); break;
    case "cancel": await chrome.downloads.cancel(id); break;
    case "erase": await chrome.downloads.erase({ id }); break;
    case "download": if (/^https?:\/\//i.test(m.url || "")) await chrome.downloads.download({ url: m.url }); break;
    case "refresh": await snapshot(); return;
    default: return;
  }
  if (typeof id === "number") await sendItem(id);
}

function connect() {
  if (port) return;
  try { port = chrome.runtime.connectNative(HOST); } catch (e) { port = null; status(false, String(e)); return; }
  port.onMessage.addListener(m => { run(m).catch(e => send({ type: "error", browser: browserName(), message: String(e && e.message || e) })); });
  port.onDisconnect.addListener(() => {
    const err = chrome.runtime.lastError ? chrome.runtime.lastError.message : "";
    port = null;
    status(false, /not found/i.test(err) ? "Ledge isn't set up for this browser yet: in Ledge open Downloads › Browser setup › Connect." : err || "Disconnected from Ledge.");
  });
}

chrome.downloads.onCreated.addListener(d => { send({ type: "item", browser: browserName(), item: slim(d) }); startPoll(); });
chrome.downloads.onChanged.addListener(delta => { sendItem(delta.id); if (delta.state || delta.paused) startPoll(); });
chrome.downloads.onErased.addListener(id => send({ type: "erased", browser: browserName(), id }));
chrome.runtime.onStartup.addListener(connect);
chrome.runtime.onInstalled.addListener(connect);
chrome.runtime.onMessage.addListener((m, _s, reply) => { if (m === "reconnect") { connect(); reply(true); } });
chrome.alarms.create("ledge-reconnect", { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => connect());
connect();
