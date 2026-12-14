// Chrome/Edge: paplašinājuma pogas klikšķis → aktīvajai lapai (Brauzer to dara pats, bez fona skripta)
try {
  chrome.action.onClicked.addListener(function (tab) {
    if (tab && tab.id != null) chrome.tabs.sendMessage(tab.id, { bzAction: true }).catch(function () { });
  });
} catch (e) { }
