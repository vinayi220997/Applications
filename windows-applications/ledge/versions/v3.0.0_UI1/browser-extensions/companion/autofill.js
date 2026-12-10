// Ledge Companion: suggests Password Wallet logins under sign-in boxes, fills the one you pick, and offers to save
// a new login after you sign in. Passwords come from Ledge only when you click a login; nothing is kept in the page.
(() => {
  if (window.__ledgeCompanion) return;
  window.__ledgeCompanion = true;
  const send = m => new Promise(res => { try { chrome.runtime.sendMessage(Object.assign({ autofill: "" }, m), r => res(chrome.runtime.lastError ? null : r)); } catch (e) { res(null); } });

  const visible = el => !!(el && el.offsetParent !== null && el.getClientRects().length);
  const pwFields = () => [...document.querySelectorAll('input[type="password"]')].filter(visible);
  function userFieldFor(pw) {
    const scope = pw.form || document;
    const inputs = [...scope.querySelectorAll('input')].filter(i => visible(i) && /^(text|email|tel|)$/.test(i.type) && i !== pw);
    const before = inputs.filter(i => i.compareDocumentPosition(pw) & Node.DOCUMENT_POSITION_FOLLOWING);
    const pick = before.reverse().find(i => /user|mail|login|name|account|id/i.test(i.name + i.id + i.autocomplete)) || before[0];
    return pick || null;
  }

  // ---- the little list under the box
  let box = null;
  function close() { if (box) { box.remove(); box = null; } }
  function setValue(el, v) {
    if (!el) return;
    const proto = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value");
    proto.set.call(el, v);
    el.dispatchEvent(new Event("input", { bubbles: true }));
    el.dispatchEvent(new Event("change", { bubbles: true }));
  }
  // ---- 3.0 (W17): a strong password on sign-up pages, made in this page with the browser's secure random numbers
  function isNewPassword(pw) {
    if (/new-password/i.test(pw.autocomplete || "")) return true;
    if (/current-password/i.test(pw.autocomplete || "")) return false;
    const scope = pw.form || document;
    if ([...scope.querySelectorAll('input[type="password"]')].filter(visible).length >= 2) return true;
    const text = ((pw.form && pw.form.innerText) || document.title || "").slice(0, 4000);
    return /sign ?up|register|create (an |your )?account|new password|choose a password|join/i.test(text);
  }
  function strongPassword(n = 20) {
    const sets = ["ABCDEFGHJKLMNPQRSTUVWXYZ", "abcdefghijkmnopqrstuvwxyz", "23456789", "!@#$%^&*-_=+?"];
    const all = sets.join("");
    const pick = (chars) => { const a = new Uint32Array(1); let x; do { crypto.getRandomValues(a); x = a[0]; } while (x >= Math.floor(4294967296 / chars.length) * chars.length); return chars[x % chars.length]; };
    const out = sets.map(pick);                       // at least one of each kind
    while (out.length < n) out.push(pick(all));
    for (let i = out.length - 1; i > 0; i--) { const a = new Uint32Array(1); crypto.getRandomValues(a); const j = a[0] % (i + 1); [out[i], out[j]] = [out[j], out[i]]; }
    return out.join("");
  }
  function fillStrong(pw) {
    const p = strongPassword();
    const scope = pw.form || document;
    const targets = [...scope.querySelectorAll('input[type="password"]')].filter(f => visible(f) && (f === pw || !f.value));
    for (const f of targets) setValue(f, p);
    const user = userFieldFor(pw);
    // kept in the browser's memory for this tab, so Ledge offers to save it after you sign up
    send({ autofill: "remember", username: user ? user.value : "", password: p });
  }

  function show(anchor, r, pw) {
    close();
    const rect = anchor.getBoundingClientRect();
    box = document.createElement("div");
    box.setAttribute("data-ledge", "suggestions");
    const shadow = box.attachShadow({ mode: "closed" });
    const dark = matchMedia("(prefers-color-scheme: dark)").matches;
    shadow.innerHTML = `<style>
      .l{position:fixed;z-index:2147483647;min-width:240px;max-width:360px;font:13px system-ui,sans-serif;border-radius:10px;padding:4px;
         background:${dark ? "#2b2b2b" : "#fff"};color:${dark ? "#f3f3f3" : "#1b1b1b"};box-shadow:0 8px 24px #0004;border:1px solid #8883}
      .h{font-size:11px;opacity:.7;padding:4px 8px}
      button{all:unset;display:block;box-sizing:border-box;width:100%;padding:6px 8px;border-radius:6px;cursor:pointer}
      button:hover,button:focus{background:${dark ? "#ffffff14" : "#0000000d"}}
      .u{font-weight:600}.t{font-size:11px;opacity:.7}</style><div class="l"></div>`;
    const list = shadow.querySelector(".l");
    list.style.left = Math.max(4, rect.left) + "px";
    list.style.top = Math.min(innerHeight - 40, rect.bottom + 4) + "px";
    const head = document.createElement("div"); head.className = "h"; head.textContent = "Ledge Password Wallet"; list.append(head);
    if (r.newPassword) {
      const g = document.createElement("button"); g.setAttribute("data-ledge", "strong");
      g.innerHTML = '<div class="u">Use a strong password</div><div class="t">20 random characters, filled in here and offered for saving to your wallet</div>';
      g.onclick = () => { close(); fillStrong(pw); };
      list.append(g);
    }
    if (!r.available || r.newPassword) { /* sign-up page or Ledge not connected: only the strong password */ }
    else if (r.locked) {
      const b = document.createElement("button"); b.innerHTML = '<div class="u">Unlock the wallet in Ledge</div><div class="t">Then click this box again</div>';
      b.onclick = () => { send({ autofill: "unlock" }); close(); };
      list.append(b);
    } else {
      for (const it of r.items) {
        const b = document.createElement("button");
        const u = document.createElement("div"); u.className = "u"; u.textContent = it.username || "(no username)";
        const t = document.createElement("div"); t.className = "t"; t.textContent = it.title;
        b.append(u, t);
        b.onclick = async () => {
          close();
          const s = await send({ autofill: "fill", id: it.id });
          if (!s || s.error) return;
          const user = userFieldFor(pw);
          setValue(user, s.username);
          setValue(pw, s.password);
        };
        list.append(b);
      }
    }
    document.documentElement.append(box);
  }

  async function onFocus(e) {
    const el = e.target;
    if (!(el instanceof HTMLInputElement)) return;
    const pws = pwFields();
    if (!pws.length) return;
    const pw = el.type === "password" ? el : pws.find(p => userFieldFor(p) === el);
    if (!pw) return;
    const signUp = isNewPassword(pw);
    if (signUp && el.type !== "password") return;   // a sign-up form: saved logins don't belong under its email box
    const fresh = el.type === "password" && signUp;
    const r = (await send({ autofill: "query" })) || { available: false };
    r.newPassword = fresh;
    if (!fresh && !r.available) return;
    if (!fresh && !r.locked && (!r.items || !r.items.length)) return;
    if (document.activeElement === el) show(el, r, pw);
  }
  document.addEventListener("focusin", onFocus, true);
  document.addEventListener("mousedown", e => { if (box && !e.composedPath().includes(box)) close(); }, true);
  document.addEventListener("keydown", e => { if (e.key === "Escape") close(); }, true);
  addEventListener("scroll", close, true);

  // ---- offer to save after signing in
  function remember(form) {
    const pw = (form ? [...form.querySelectorAll('input[type="password"]')] : pwFields()).find(p => p.value);
    if (!pw) return;
    const user = userFieldFor(pw);
    send({ autofill: "remember", username: user ? user.value : "", password: pw.value });
  }
  document.addEventListener("submit", e => remember(e.target), true);
  document.addEventListener("click", e => {
    const b = e.target instanceof Element && e.target.closest('button,input[type="submit"]');
    if (b && pwFields().some(p => p.value)) remember(b.form || null);
  }, true);

  async function offer() {
    const p = await send({ autofill: "pending" });
    if (!p) return;
    const q = await send({ autofill: "query" });
    if (!q || !q.available || q.offerSave === false) return;
    if (q.items && q.items.some(i => i.username === p.username)) { /* the wallet already has it: Ledge updates it only if changed */ }
    const bar = document.createElement("div");
    const shadow = bar.attachShadow({ mode: "closed" });
    const dark = matchMedia("(prefers-color-scheme: dark)").matches;
    shadow.innerHTML = `<style>.b{position:fixed;right:16px;top:16px;z-index:2147483647;font:13px system-ui,sans-serif;max-width:340px;padding:12px;border-radius:12px;
      background:${dark ? "#2b2b2b" : "#fff"};color:${dark ? "#f3f3f3" : "#1b1b1b"};box-shadow:0 8px 24px #0004;border:1px solid #8883}
      button{font:inherit;margin:8px 8px 0 0;padding:5px 12px;border-radius:6px;border:1px solid #8885;background:transparent;color:inherit;cursor:pointer}
      .p{background:#2563eb;color:#fff;border-color:#2563eb}</style>
      <div class="b"><b>Save this login to Ledge?</b><div class="m"></div><button class="p">Save</button><button class="n">Not now</button></div>`;
    shadow.querySelector(".m").textContent = (p.username || "(no username)") + " on " + location.hostname + (q.locked ? " (unlock the wallet in Ledge first)" : "");
    shadow.querySelector(".p").onclick = async () => {
      const r = await send({ autofill: "save" });
      shadow.querySelector(".m").textContent = r && r.result === "added" ? "Saved." : r && r.result === "updated" ? "Password updated." : r && r.result === "same" ? "Already saved." : (r && r.result) || "Ledge isn't connected.";
      setTimeout(() => bar.remove(), 1800);
    };
    shadow.querySelector(".n").onclick = () => { send({ autofill: "dismiss" }); bar.remove(); };
    document.documentElement.append(bar);
  }
  offer();
})();
