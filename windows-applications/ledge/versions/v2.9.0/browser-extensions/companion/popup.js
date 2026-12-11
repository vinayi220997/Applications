async function show() {
  const s = await chrome.storage.session.get(["ledge", "error"]);
  document.getElementById("state").textContent = s.ledge ? "Connected: downloads appear in Ledge, and Password Wallet logins are suggested on sign-in pages while the wallet is unlocked." : (s.error || "Not connected to Ledge.");
}
document.getElementById("again").addEventListener("click", async () => { await chrome.runtime.sendMessage("reconnect"); setTimeout(show, 800); });
show();
