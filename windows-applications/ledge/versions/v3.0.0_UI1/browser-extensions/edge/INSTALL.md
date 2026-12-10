# Install Ledge Companion in Microsoft Edge

Browsers only add extensions from their store or from a folder in Developer mode, so these steps are yours.

## Easiest way (from Ledge)
1. On the Ledge bar open the **Downloads** tool and expand **Browser setup**.
2. Press **1. Connect Ledge to Chrome and Edge**. This registers Ledge with the browser (for your Windows user only).
3. Press **2. Show the browser extension folder**. Ledge opens a folder that already has the extension in it.
4. In Microsoft Edge open `edge://extensions`, turn on **Developer mode**, choose **Load unpacked** and pick that folder.
5. Restart Microsoft Edge once. Downloads now show in Ledge; sign-in boxes show your wallet logins.

## From this zip instead
1. Unzip `ledge-companion-edge-1.1.0.zip` to a folder you'll keep (the browser loads it from there every time).
2. Do step 1–2 above in Ledge (the connection is still needed).
3. In `edge://extensions` turn on Developer mode, **Load unpacked**, pick the unzipped folder.

## Update
Replace the folder's files with the new version and press the reload arrow on the extension's card in `edge://extensions`.
Your settings stay. Ledge's own data (download history, wallet) is in Ledge, not in the browser.

## Turn password suggestions off
Ledge › Settings › Browser companion: untick **Suggest saved passwords in Chrome and Edge** or **Offer to save new logins to the Password Wallet**.

## Remove
`edge://extensions` › Ledge Companion › **Remove**. Then, if you like, Ledge › Settings › Extensions › Browser companion › Uninstall.

## If it says "Ledge isn't running" or nothing appears
- Ledge must be running, with the Browser companion extension turned on.
- Press **Connect again** in Browser setup, then restart the browser.
- The extension id on its card must be `dekcamgfhdopngiacaajljpeibjlonhg`. A different id means the `key` line was
  removed from `manifest.json`; put it back.
