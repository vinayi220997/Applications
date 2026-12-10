// Toolbar popup: actions for this page (only those Ledge offers right now) and the connection state.
const SHOWN = [
  ["link.clean", "Copy clean link (no tracking)"],
  ["link.shorten", "Copy short link"],
  ["reminder.add", "Remind me about this page in 30 minutes"],
  ["launcher.add-group", "Save all tabs as a Launcher group"],
];
async function show() {
  const s = await chrome.storage.session.get(["ledge", "error"]);
  document.getElementById("state").textContent = s.ledge ? "Connected to Ledge: downloads, Password Wallet suggestions and strong passwords on sign-up pages." : (s.error || "Not connected to Ledge.");
  const box = document.getElementById("actions");
  box.textContent = "";
  if (!s.ledge) return;
  const list = await chrome.runtime.sendMessage({ ledgeAction: "list" });
  const offered = new Set(((list && list.items) || []).map(a => a.id));
  for (const [id, title] of SHOWN) {
    if (!offered.has(id)) continue;
    const b = document.createElement("button");
    b.textContent = title;
    b.onclick = async () => {
      const r = await chrome.runtime.sendMessage({ ledgeAction: id });
      document.getElementById("result").textContent = (r && r.message) || (r && r.ok ? "Done." : "Didn't work.");
    };
    box.append(b);
  }
  if (!box.children.length) box.textContent = "Turn on Link tools, Reminders or Launcher in Ledge to see actions here.";
}
document.getElementById("again").addEventListener("click", async () => { await chrome.runtime.sendMessage("reconnect"); setTimeout(show, 800); });
show();
