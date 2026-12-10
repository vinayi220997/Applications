// Starts Chrome (Playwright's Chrome for Testing build, but driven by nothing) with the Ledge Downloads extension
// loaded, and serves a page that downloads two files: fast.bin (200 KB) and slow.bin (8 MB at 128 KB/s).
// Ledge's self-test then pauses, resumes, cancels and retries through its Downloads tool.
// It stops when Ledge writes <work>/done, or after 150 s.
// Usage: node downloads-e2e.js <unpacked extension folder> <work folder>
const http = require("http");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { spawn } = require("child_process");
const { chromium } = require("playwright");   // only for the path of the browser it installed

const [extDir, work] = process.argv.slice(2);
const log = (...a) => fs.appendFileSync(path.join(work, "browser.log"), a.join(" ") + "\n");

const server = http.createServer((req, res) => {
  log("request", req.url);
  if (req.url.startsWith("/fast.bin")) {
    const body = Buffer.alloc(200 * 1024, 7);
    res.writeHead(200, { "Content-Type": "application/octet-stream", "Content-Length": body.length, "Content-Disposition": "attachment; filename=fast.bin" });
    res.end(body);
  } else if (req.url.startsWith("/slow.bin")) {
    const total = 8 * 1024 * 1024, chunk = 32 * 1024;
    res.writeHead(200, { "Content-Type": "application/octet-stream", "Content-Length": total, "Content-Disposition": "attachment; filename=slow.bin" });
    let sent = 0;
    const t = setInterval(() => {
      if (res.destroyed) return clearInterval(t);
      const n = Math.min(chunk, total - sent);
      res.write(Buffer.alloc(n, 1)); sent += n;
      if (sent >= total) { clearInterval(t); res.end(); }
    }, 250);
    req.on("close", () => clearInterval(t));
  } else {
    res.writeHead(200, { "Content-Type": "text/html" });
    // wait a moment so the extension has connected to Ledge, then start both downloads
    res.end('<!doctype html><title>downloads</title><a id="f" href="/fast.bin" download>fast</a> <a id="s" href="/slow.bin" download>slow</a>' +
      '<script>setTimeout(()=>document.getElementById("f").click(),4000);setTimeout(()=>document.getElementById("s").click(),5000);</script>');
  }
});

(async () => {
  await new Promise(r => server.listen(0, "127.0.0.1", r));
  const port = server.address().port;
  const profile = path.join(work, "profile");
  const downloads = path.join(work, "downloads");
  fs.mkdirSync(path.join(profile, "Default"), { recursive: true });
  fs.mkdirSync(downloads, { recursive: true });
  fs.writeFileSync(path.join(profile, "Default", "Preferences"), JSON.stringify({
    download: { default_directory: downloads, prompt_for_download: false },
    profile: { default_content_setting_values: { automatic_downloads: 1 } },
  }));
  // With --user-data-dir, Chrome looks for native hosts in <user data>/NativeMessagingHosts: copy what Ledge registered
  const reg = path.join(os.homedir(), ".config/chromium/NativeMessagingHosts/com.ledge.downloads.json");
  fs.mkdirSync(path.join(profile, "NativeMessagingHosts"), { recursive: true });
  fs.copyFileSync(reg, path.join(profile, "NativeMessagingHosts", "com.ledge.downloads.json"));
  const proc = spawn(chromium.executablePath(), [
    `--user-data-dir=${profile}`, `--disable-extensions-except=${extDir}`, `--load-extension=${extDir}`,
    "--no-first-run", "--no-default-browser-check", "--disable-gpu", "--no-sandbox", "--window-position=1250,0", "--window-size=340,240", `http://127.0.0.1:${port}/`,
  ], { stdio: ["ignore", "ignore", fs.openSync(path.join(work, "chrome.log"), "w")] });
  proc.on("exit", c => log("chrome exited", c));
  const until = Date.now() + 150000;
  while (Date.now() < until && !fs.existsSync(path.join(work, "done"))) await new Promise(r => setTimeout(r, 500));
  log("files", fs.readdirSync(downloads).join(", "));
  proc.kill();
  server.close();
  process.exit(0);
})().catch(e => { log("error", e.stack || String(e)); process.exit(1); });
