async function show() {
  const s = await chrome.storage.session.get(["ledge", "error"]);
  document.getElementById("state").textContent = s.ledge ? "Connected: your downloads appear in Ledge's Downloads tool." : (s.error || "Not connected to Ledge.");
}
document.getElementById("again").addEventListener("click", async () => { await chrome.runtime.sendMessage("reconnect"); setTimeout(show, 800); });
show();
