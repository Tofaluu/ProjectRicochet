// Takes players along from the game's old address to the new one: browsers keep what a site saves per address. move.html
// leaves it with the server (/api/move) and passes on a code that works once; the game's page swaps it for the progress.
window.rocadeCarry = (function () {
  var OLD = 'https://ricochet.thomasliu.dev', NEW = 'https://playrocade.com', api = '';
  if (location.hostname === 'localhost' || location.hostname === '127.0.0.1') { // Tools/serve-web.py stands in for both
    OLD = 'http://localhost:' + location.port;
    NEW = 'http://127.0.0.1:' + location.port;
    api = 'http://localhost:5022';
  }

  // Unity's PlayerPrefs file: 16 bytes of header, then name length, name, type or text length, value.
  function parse(bytes) {
    var view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength), text = new TextDecoder(), at = 16, saved = {};
    function string(length) { at += length; return text.decode(bytes.subarray(at - length, at)); }
    while (at < bytes.length) {
      var name = string(bytes[at++]), type = bytes[at++], value;
      if (type < 0x80) value = string(type);
      else if (type === 0x80) { at += 4; value = string(view.getUint32(at - 4, true)); }
      else if (type === 0xfe) { at += 4; value = view.getInt32(at - 4, true); }
      else if (type === 0xfd) { at += 4; continue; } // a fraction: the game saves none
      else throw new Error('Unknown value');
      if (name.indexOf('Ricochet.') === 0) saved[name] = value;
    }
    return saved;
  }

  // What the game saved at this address, or null if nothing.
  function read() {
    return new Promise(function (resolve, reject) {
      var open = indexedDB.open('/idbfs');
      open.onupgradeneeded = function () { open.transaction.abort(); }; // never played here: don't make one
      open.onerror = function (e) { e.preventDefault(); open.error && open.error.name === 'AbortError' ? resolve(null) : reject(open.error); };
      open.onsuccess = function () {
        var db = open.result, best = null;
        if (!db.objectStoreNames.contains('FILE_DATA')) { db.close(); return resolve(null); }
        var cursor = db.transaction('FILE_DATA').objectStore('FILE_DATA').openCursor();
        cursor.onerror = function () { db.close(); reject(cursor.error); };
        cursor.onsuccess = function () {
          var row = cursor.result;
          if (row) {
            if (/\/PlayerPrefs$/.test(row.key) && row.value.contents && (!best || row.value.timestamp > best.timestamp)) best = row.value;
            return row.continue();
          }
          db.close();
          try { resolve(best ? parse(best.contents) : null); } catch (e) { reject(e); }
        };
      };
    });
  }

  function post(path, body) {
    var stop = new AbortController(), timer = setTimeout(function () { stop.abort(); }, 6000);
    return fetch(api + path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body), signal: stop.signal })
      .then(function (answer) { if (!answer.ok) throw new Error(answer.status); return answer.json(); })
      .finally(function () { clearTimeout(timer); });
  }

  function remember(key) { try { localStorage.setItem(key, '1'); } catch (e) { } }
  function remembers(key) { try { return localStorage.getItem(key) === '1'; } catch (e) { return false; } }

  return {
    // The old address: where to go, the code included if there is anything to bring.
    leave: function () {
      var to = NEW + '/' + location.search;
      return read().then(function (saved) {
        if (!saved || !saved['Ricochet.GuestId']) return to;
        return post('/api/move', { guestId: saved['Ricochet.GuestId'], saved: saved }).then(function (left) { return to + '#move=' + left.code; });
      });
    },

    // The new address, before the game starts: keeps what came along for CarriedProgress.cs. Never fails.
    take: function () {
      var code = /^#move=([0-9a-f]{64})$/.exec(location.hash);
      if (!code) return Promise.resolve();
      history.replaceState(null, '', location.pathname + location.search);
      if (remembers('rocade.moved')) return Promise.resolve(); // since then the player lives here
      return read().catch(function () { return null; }).then(function (here) {
        var id = (here && here['Ricochet.GuestId']) || '';
        // Merging with progress that's here already: only straight from our own old page, never from anyone's link.
        if (id && document.referrer.indexOf(OLD + '/') !== 0) return;
        return post('/api/move/take', { code: code[1], guestId: id }).then(function (result) {
          remember('rocade.moved');
          if (!result.saved) return;
          result.saved['Ricochet.GuestId'] = result.guestId;
          window.rocadeCarried = JSON.stringify(result.saved);
        });
      }).catch(function () { });
    }
  };
})();
