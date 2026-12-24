// Browser builds: the daily reminder's notifications for ReminderPush.cs. They're shown by the service worker (sw.js at the
// site's root), which also runs while the game is closed.
var RicochetReminder = {
  $reminder__deps: ['$stringToUTF8', '$lengthBytesUTF8', 'malloc', 'free'],
  $reminder: {
    supported: function () {
      return window.isSecureContext && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window;
    },
    // On this PC the page keeps its ?server= address when a notification opens it.
    register: function () {
      var local = location.hostname === 'localhost' || location.hostname === '127.0.0.1';
      return navigator.serviceWorker.register('/sw.js' + (local ? location.search : ''), { scope: '/' })
        .then(function () { return navigator.serviceWorker.ready; });
    },
    key: function (base64url) {
      var text = atob(base64url.replace(/-/g, '+').replace(/_/g, '/'));
      return Uint8Array.from(text, function (c) { return c.charCodeAt(0); });
    },
    base64url: function (buffer) {
      return btoa(String.fromCharCode.apply(null, new Uint8Array(buffer))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    },
    answer: function (callback, kind, text) {
      var size = lengthBytesUTF8(text) + 1, ptr = _malloc(size);
      stringToUTF8(text, ptr, size);
      {{{ makeDynCall('vii', 'callback') }}}(kind, ptr);
      _free(ptr);
    }
  },

  // PushSupport in Game/ReminderOffer.cs.
  Ricochet_PushSupport: function () {
    if (!reminder.supported()) {
      var apple = /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
      return apple && !navigator.standalone ? 4 : 0;
    }
    return Notification.permission === 'granted' ? 2 : Notification.permission === 'denied' ? 3 : 1;
  },

  // Asks if needed and subscribes: (1, subscription as JSON), (0, "") the player said no, (-1, message).
  Ricochet_PushSubscribe: function (keyText, callback) {
    var key = reminder.key(UTF8ToString(keyText));
    Notification.requestPermission().then(function (permission) {
      if (permission !== 'granted') {
        reminder.answer(callback, 0, '');
        return;
      }
      // A browser that can't reach its push service may never answer.
      var late = new Promise(function (resolve, reject) { setTimeout(function () { reject(new Error('No answer from the push service')); }, 30000); });
      return Promise.race([late, reminder.register().then(function (worker) {
        return worker.pushManager.getSubscription().then(function (old) {
          // One made with another server key can't be used (or replaced) until it's gone.
          var same = old && old.options.applicationServerKey && reminder.base64url(old.options.applicationServerKey) === reminder.base64url(key);
          if (same) return old;
          return (old ? old.unsubscribe() : Promise.resolve()).then(function () {
            return worker.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: key });
          });
        });
      })]).then(function (subscription) {
        reminder.answer(callback, 1, JSON.stringify({
          endpoint: subscription.endpoint,
          p256dh: reminder.base64url(subscription.getKey('p256dh')),
          auth: reminder.base64url(subscription.getKey('auth'))
        }));
      });
    }).catch(function (error) {
      console.warn('[Reminder]', error);
      reminder.answer(callback, -1, "Notifications couldn't be turned on in this browser.");
    });
  },

  Ricochet_PushUnsubscribe: function () {
    if (!reminder.supported()) return;
    navigator.serviceWorker.getRegistration('/').then(function (worker) {
      return worker && worker.pushManager.getSubscription();
    }).then(function (subscription) {
      if (subscription) subscription.unsubscribe();
    }).catch(function () { });
  },

  // A notification clicked while the game is open (closed, it opens at ?daily=1).
  Ricochet_OnReminderClick: function (callback) {
    if (!('serviceWorker' in navigator)) return;
    navigator.serviceWorker.addEventListener('message', function (e) {
      if (e.data === 'ricochet-daily') {{{ makeDynCall('v', 'callback') }}}();
    });
  },

  Ricochet_TimeZone: function (callback) {
    var zone = '';
    try { zone = Intl.DateTimeFormat().resolvedOptions().timeZone || ''; } catch (e) { }
    reminder.answer(callback, 1, zone);
  }
};
autoAddDeps(RicochetReminder, '$reminder');
mergeInto(LibraryManager.library, RicochetReminder);
