// Starts Chrome (Playwright's Chrome for Testing build) with the Ledge Companion extension loaded and checks the
// password suggestions end to end against a running Ledge:
//   1. on http://127.0.0.1:<port>/login, clicking the user box lists the wallet's login for that site; picking it fills both boxes
//   2. on http://localhost:<port>/login (another site) nothing is suggested
//   3. signing in with a new login shows "Save this login to Ledge?"; Save adds it to the wallet
// The suggestion list and the save banner are in closed shadow roots, so they are found through the DevTools
// protocol (DOM.getDocument with pierce) and clicked with the real mouse.
// Ledge writes <work>/go when it is ready, and <work>/done to stop. Results go to <work>/result.json.
// Usage: node autofill-e2e.js <unpacked extension folder> <work folder> <expected user> <expected password>
const http = require("http");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawn } = require("child_process");
const { chromium } = require("playwright");

const [extDir, work, expUser, expPw] = process.argv.slice(2);
const log = (...a) => fs.appendFileSync(path.join(work, "browser.log"), a.join(" ") + "\n");
const sleep = ms => new Promise(r => setTimeout(r, ms));
const result = {};
const save = () => fs.writeFileSync(path.join(work, "result.json"), JSON.stringify(result, null, 1));

const page = (title) => `<!doctype html><title>${title}</title><body style="font:14px sans-serif;margin:30px">
<h3>${title}</h3><form method="post" action="/welcome">
<p><label>Email <input id="user" name="username" autocomplete="username" style="width:220px"></label></p>
<p><label>Password <input id="pw" name="password" type="password" autocomplete="current-password" style="width:220px"></label></p>
<p><button id="go" type="submit">Sign in</button></p></form></body>`;
const signup = `<!doctype html><title>Create your account</title><body style="font:14px sans-serif;margin:30px">
<h3>Create your account</h3><form method="post" action="/welcome">
<p><label>Email <input id="nuser" name="email" autocomplete="username" style="width:220px"></label></p>
<p><label>Password <input id="npw" name="password" type="password" autocomplete="new-password" style="width:220px"></label></p>
<p><label>Repeat <input id="npw2" name="password2" type="password" autocomplete="new-password" style="width:220px"></label></p>
<p><button id="create" type="submit">Sign up</button></p></form></body>`;
const server = http.createServer((req, res) => {
  log("request", req.method, req.url);
  if (req.url.startsWith("/signup")) { res.writeHead(200, { "Content-Type": "text/html" }); res.end(signup); return; }
  if (req.url.startsWith("/welcome")) { req.resume(); res.writeHead(200, { "Content-Type": "text/html" }); res.end("<!doctype html><title>welcome</title><body style='font:14px sans-serif;margin:30px'><h3>Signed in</h3></body>"); }
  else { res.writeHead(200, { "Content-Type": "text/html" }); res.end(page("Sign in to Test site")); }
});

function walk(n, f, out = []) {
  if (f(n)) out.push(n);
  for (const c of [...(n.children || []), ...(n.shadowRoots || []), ...(n.contentDocument ? [n.contentDocument] : [])]) walk(c, f, out);
  return out;
}
const text = n => n.nodeType === 3 ? n.nodeValue : (n.children || []).map(text).join(" ");

async function pierced(cdp) { return (await cdp.send("DOM.getDocument", { depth: -1, pierce: true })).root; }
async function clickNode(p, cdp, node) {
  const { model } = await cdp.send("DOM.getBoxModel", { nodeId: node.nodeId });
  const q = model.border; const x = (q[0] + q[4]) / 2, y = (q[1] + q[5]) / 2;
  await p.mouse.click(x, y);
}
async function findButton(cdp, needle, seconds) {
  for (let i = 0; i < seconds * 4; i++) {
    const root = await pierced(cdp);
    const b = walk(root, n => n.nodeName === "BUTTON" && text(n).includes(needle))[0];
    if (b) return b;
    await sleep(250);
  }
  return null;
}

(async () => {
  await new Promise(r => server.listen(0, "127.0.0.1", r));
  const port = server.address().port;
  const profile = path.join(work, "profile");
  fs.mkdirSync(path.join(profile, "Default"), { recursive: true });
  // the browser's own password manager would cover the boxes: off
  fs.writeFileSync(path.join(profile, "Default", "Preferences"), JSON.stringify({ credentials_enable_service: false, profile: { password_manager_enabled: false } }));
  const reg = path.join(os.homedir(), ".config/chromium/NativeMessagingHosts/com.ledge.downloads.json");
  fs.mkdirSync(path.join(profile, "NativeMessagingHosts"), { recursive: true });
  fs.copyFileSync(reg, path.join(profile, "NativeMessagingHosts", "com.ledge.downloads.json"));
  const proc = spawn(chromium.executablePath(), [
    `--user-data-dir=${profile}`, `--disable-extensions-except=${extDir}`, `--load-extension=${extDir}`, "--remote-debugging-port=0",
    "--no-first-run", "--no-default-browser-check", "--disable-gpu", "--no-sandbox", "--window-position=900,0", "--window-size=640,520", "about:blank",
  ], { stdio: ["ignore", "ignore", fs.openSync(path.join(work, "chrome.log"), "w")] });
  proc.on("exit", c => log("chrome exited", c));
  try {
    const portFile = path.join(profile, "DevToolsActivePort");
    for (let i = 0; i < 80 && !fs.existsSync(portFile); i++) await sleep(250);
    const dev = fs.readFileSync(portFile, "utf8").split("\n")[0];
    const browser = await chromium.connectOverCDP(`http://127.0.0.1:${dev}`);
    const ctx = browser.contexts()[0];
    const p = ctx.pages()[0] || await ctx.newPage();
    const cdp = await ctx.newCDPSession(p);
    result.connected = true; save();
    for (let i = 0; i < 240 && !fs.existsSync(path.join(work, "go")); i++) await sleep(250);

    // 1. suggestions on the saved site
    await p.goto(`http://127.0.0.1:${port}/login`);
    await sleep(800);
    await p.click("#user");
    const pick = await findButton(cdp, expUser, 10);
    result.suggested = !!pick;
    await p.screenshot({ path: path.join(work, "autofill-suggestions.png") });
    if (pick) {
      await clickNode(p, cdp, pick);
      for (let i = 0; i < 20 && !(await p.inputValue("#pw")); i++) await sleep(250);
      result.filledUser = await p.inputValue("#user");
      result.filledPassword = (await p.inputValue("#pw")) === expPw;
    }
    save();

    // 2. another site: nothing
    await p.goto(`http://localhost:${port}/login`);
    await sleep(800);
    await p.click("#user");
    await sleep(2500);
    const root = await pierced(cdp);
    result.otherSiteSuggestions = walk(root, n => n.nodeName === "BUTTON" && text(n).includes(expUser)).length;
    save();

    // 3. save a new login after signing in
    await p.goto(`http://127.0.0.1:${port}/login`);
    await sleep(800);
    await p.keyboard.press("Escape");
    await p.fill("#user", "bob@example.com");
    await p.fill("#pw", "N3w-Pass-word!77");
    await Promise.all([p.waitForNavigation(), p.click("#go")]);
    const saveBtn = await findButton(cdp, "Save", 10);
    result.offeredSave = !!saveBtn;
    await p.screenshot({ path: path.join(work, "autofill-save-offer.png") });
    if (saveBtn) {
      await clickNode(p, cdp, saveBtn);
      await sleep(600);
      const r2 = await pierced(cdp);
      result.saveMessage = walk(r2, n => n.nodeType === 1 && /^(Saved\.|Password updated\.|Already saved\.)/.test(text(n).trim()) && (n.children || []).every(c => c.nodeType === 3))
        .map(n => text(n).trim())[0] || walk(r2, n => n.nodeName === "DIV" && (n.attributes || []).includes("m")).map(text)[0] || "";
    }
    save();

    // 4. (3.0, W17) sign-up page: "Use a strong password" fills both boxes; after signing up Ledge offers to save it
    await p.goto(`http://127.0.0.1:${port}/signup`);
    await sleep(800);
    await p.fill("#nuser", "carol@example.com");
    await p.click("#npw");
    const strong = await findButton(cdp, "Use a strong password", 10);
    result.strongOffered = !!strong;
    await p.screenshot({ path: path.join(work, "signup-strong.png") });
    if (strong) {
      await clickNode(p, cdp, strong);
      await sleep(500);
      const a = await p.inputValue("#npw"), b = await p.inputValue("#npw2");
      result.strongSame = a === b; result.strongLength = a.length;
      result.strongKinds = [/[A-Z]/, /[a-z]/, /[0-9]/, /[^A-Za-z0-9]/].every(r => r.test(a));
      fs.writeFileSync(path.join(work, "strong.txt"), a);
      await Promise.all([p.waitForNavigation(), p.click("#create")]);
      const saveBtn2 = await findButton(cdp, "Save", 10);
      result.strongSaveOffered = !!saveBtn2;
      if (saveBtn2) { await clickNode(p, cdp, saveBtn2); await sleep(800); }
    }
    save();

    // 5. (3.0, A5) the companion runs Ledge actions (what the right-click menu and the popup call)
    try {
      let sw = ctx.serviceWorkers().find(w => w.url().includes("background"));
      for (let k = 0; !sw && k < 20; k++) { await sleep(250); sw = ctx.serviceWorkers().find(w => w.url().includes("background")); }
      if (sw) {
        // the extension's own popup page talks to its background worker, as the toolbar popup does
        // the extension's id comes from the "key" in its manifest (the same id on every PC)
        const key = JSON.parse(fs.readFileSync(path.join(extDir, "manifest.json"), "utf8")).key;
        const id = [...require("crypto").createHash("sha256").update(Buffer.from(key, "base64")).digest("hex").slice(0, 32)].map(c => String.fromCharCode(97 + parseInt(c, 16))).join("");
        result.swUrl = sw.url();
        const pp = await ctx.newPage();
        await pp.goto(`chrome-extension://${id}/popup.html`);
        await sleep(1500);
        const send = (m) => pp.evaluate(msg => chrome.runtime.sendMessage(msg), m);
        const list = await send({ ledgeAction: "list" });
        result.actionIds = ((list && list.items) || []).map(a => a.id);
        result.popupButtons = await pp.$$eval("#actions button", bs => bs.map(b => b.textContent));
        await pp.screenshot({ path: path.join(work, "popup.png") });
        const clean = await send({ ledgeAction: "link.clean", input: { url: "https://example.com/a?id=1&utm_source=news&fbclid=x" } });
        result.cleanOk = !!(clean && clean.ok); result.cleanText = clean && clean.text;
        const rem = await send({ ledgeAction: "reminder.add", input: { text: "Browser test reminder", extra: { minutes: "5" } } });
        result.reminderOk = !!(rem && rem.ok);
        const bad = await send({ ledgeAction: "nothing.here", input: { text: "x" } });
        result.unknownRefused = !!(bad && bad.ok === false);
        await pp.close();
      } else result.actionIds = "no service worker";
    } catch (e) { result.actionError = String(e && e.message || e); }
    result.finished = true; save();
    for (let i = 0; i < 120 && !fs.existsSync(path.join(work, "done")); i++) await sleep(250);
    await browser.close().catch(() => {});
  } catch (e) { result.error = e.stack || String(e); save(); log("error", result.error); }
  proc.kill();
  server.close();
  process.exit(0);
})();
