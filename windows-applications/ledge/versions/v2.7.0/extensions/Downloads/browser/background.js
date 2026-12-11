// Ledge Downloads: passes download details to Ledge (through Ledge's native messaging host) and carries out
// Ledge's pause / resume / cancel / retry requests. Nothing is sent anywhere else.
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

async function run(m) {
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
