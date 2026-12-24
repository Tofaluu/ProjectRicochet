// Shows the daily reminder's notifications (Plugins/WebGL/Reminder.jslib registers it). It caches nothing: the game always
// loads from the network.
self.addEventListener('install', function () { self.skipWaiting(); });
self.addEventListener('activate', function (e) { e.waitUntil(self.clients.claim()); });

self.addEventListener('push', function (e) {
  var message = {};
  try { message = e.data.json(); } catch (error) { }
  e.waitUntil(self.registration.showNotification(message.title || 'Ricochet', {
    body: message.body || "Today's puzzle is up.",
    icon: '/icon-192.png',
    tag: 'daily'
  }));
});

self.addEventListener('notificationclick', function (e) {
  e.notification.close();
  e.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(function (pages) {
    var game = pages.find(function (page) { return new URL(page.url).pathname === '/'; });
    if (game) {
      game.postMessage('ricochet-daily');
      return game.focus();
    }
    var query = new URL(self.location.href).search.replace(/^\?/, '&').replace(/&(daily|lobby)=[^&]*/g, '');
    return self.clients.openWindow('/?daily=1' + query);
  }));
});
