// Browser builds: the daily share image (Network/ShareImage.cs). Draws the card (Game/ShareCard: today's board as it
// starts, the result, the move squares) at 1080x1350 in the wooden board's look, then shares it: phones get the system
// share sheet, desktops get the image on the clipboard, anything else the text alone. Returns 1 = share
// sheet, 2 = image copied, 3 = text copied. Sharing and copying need a recent click: the player just pressed Share.
mergeInto(LibraryManager.library, {
  // The result as text (the main Share): phones get the share sheet, anything else the clipboard. 1 = sheet, 3 = copied.
  Ricochet_ShareText: function (textPtr) {
    var text = UTF8ToString(textPtr);
    function copy() {
      function fallback() {
        var area = document.createElement('textarea');
        area.value = text;
        area.style.position = 'fixed';
        area.style.opacity = '0';
        document.body.appendChild(area);
        area.select();
        try { document.execCommand('copy'); } catch (e) { }
        document.body.removeChild(area);
        var unity = document.querySelector('canvas');
        if (unity) unity.focus();
      }
      if (navigator.clipboard && navigator.clipboard.writeText)
        navigator.clipboard.writeText(text).catch(fallback);
      else
        fallback();
    }
    // Phones and tablets only get the system share sheet (it has Copy there). A touchscreen laptop reports a coarse
    // pointer too, and Windows' share sheet has no Copy, so desktops always copy.
    var ua = navigator.userAgent || '';
    var phone = (navigator.userAgentData && navigator.userAgentData.mobile) || /Android|iPhone|iPad|iPod/i.test(ua)
      || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1); // iPads ask for desktop sites
    if (phone && navigator.share) {
      navigator.share({ text: text }).catch(function (e) { if (!e || e.name !== 'AbortError') copy(); });
      return 1;
    }
    copy();
    return 3;
  },

  Ricochet_ShareImage: function (cardPtr, textPtr) {
    var card = JSON.parse(UTF8ToString(cardPtr));
    var text = UTF8ToString(textPtr);

    function copyText() {
      function fallback() {
        var area = document.createElement('textarea');
        area.value = text;
        area.style.position = 'fixed';
        area.style.opacity = '0';
        document.body.appendChild(area);
        area.select();
        try { document.execCommand('copy'); } catch (e) { }
        document.body.removeChild(area);
        var unity = document.querySelector('canvas');
        if (unity) unity.focus();
      }
      if (navigator.clipboard && navigator.clipboard.writeText)
        navigator.clipboard.writeText(text).catch(fallback);
      else
        fallback();
    }

    function mix(hex, other, t) {
      var a = [1, 3, 5].map(function (i) { return parseInt(hex.substr(i, 2), 16); });
      var b = [1, 3, 5].map(function (i) { return parseInt(other.substr(i, 2), 16); });
      return 'rgb(' + a.map(function (v, i) { return Math.round(v + (b[i] - v) * t); }).join(',') + ')';
    }

    var W = 1080, H = 1350, FONT = '"Nunito", system-ui, sans-serif';
    var BG = '#1f1914', GOLD = '#ffd466', CREAM = '#fbf0d9', MUTED = '#c8b697';
    var canvas = document.createElement('canvas');
    canvas.width = W;
    canvas.height = H;
    var g = canvas.getContext('2d');
    g.fillStyle = BG;
    g.fillRect(0, 0, W, H);

    function font(px) { g.font = '800 ' + px + 'px ' + FONT; }
    function circle(x, y, r, fill) { g.beginPath(); g.arc(x, y, r, 0, Math.PI * 2); g.fillStyle = fill; g.fill(); }
    function ellipse(x, y, rx, ry, fill) { g.beginPath(); g.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2); g.fillStyle = fill; g.fill(); }
    function roundRect(x, y, w, h, r, fill) {
      g.beginPath();
      g.moveTo(x + r, y); g.arcTo(x + w, y, x + w, y + h, r); g.arcTo(x + w, y + h, x, y + h, r);
      g.arcTo(x, y + h, x, y, r); g.arcTo(x, y, x + w, y, r); g.closePath();
      g.fillStyle = fill; g.fill();
    }

    // Header: the logo's four dots + Ricochet, the puzzle on the right.
    var colors = card.Colors;
    [[0, 0], [1, 0], [0, 1], [1, 1]].forEach(function (p, i) { circle(78 + p[0] * 22, 128 + p[1] * 22, 10, colors[i]); });
    font(44);
    g.fillStyle = CREAM;
    g.textBaseline = 'middle';
    g.fillText('Ricochet', 126, 140);
    font(30);
    g.fillStyle = GOLD;
    g.textAlign = 'right';
    g.fillText(card.Title.toUpperCase(), W - 64, 140);
    g.textAlign = 'left';

    // The board, wooden style, as it starts.
    var n = card.Size, B = 840, bx = (W - B) / 2, by = 202;
    var frame = B * 0.45 / (n + 0.9), cell = (B - 2 * frame) / n, ox = bx + frame, oy = by + frame;
    roundRect(bx, by, B, B, frame, '#6a4426');
    g.fillStyle = '#e6c48e';
    g.fillRect(ox, oy, n * cell, n * cell);
    g.strokeStyle = '#d3ad73';
    g.lineWidth = Math.max(1, cell * 0.03);
    for (var i = 1; i < n; i++) {
      g.beginPath(); g.moveTo(ox + i * cell, oy); g.lineTo(ox + i * cell, oy + n * cell); g.stroke();
      g.beginPath(); g.moveTo(ox, oy + i * cell); g.lineTo(ox + n * cell, oy + i * cell); g.stroke();
    }
    function cx(x) { return ox + (x + 0.5) * cell; }
    function cy(y) { return oy + (n - 1 - y + 0.5) * cell; } // the grid's y grows upward

    function symbol(x, y, robot, r, alpha) {
      g.globalAlpha = alpha;
      if (robot < 0) {
        // Any robot: a ring in all four colours.
        for (var k = 0; k < 4; k++) {
          g.beginPath();
          g.arc(x, y, r * 0.75, -Math.PI / 2 + k * Math.PI / 2, k * Math.PI / 2);
          g.strokeStyle = colors[k];
          g.lineWidth = r * 0.35;
          g.stroke();
        }
      } else {
        g.fillStyle = colors[robot];
        g.beginPath();
        if (robot === 0) { g.moveTo(x, y - r); g.lineTo(x + r, y); g.lineTo(x, y + r); g.lineTo(x - r, y); }
        else if (robot === 1) { g.arc(x, y, r * 0.8, 0, Math.PI * 2); }
        else if (robot === 2) { g.moveTo(x, y - r * 0.85); g.lineTo(x + r, y + r * 0.7); g.lineTo(x - r, y + r * 0.7); }
        else {
          for (var s = 0; s < 10; s++) {
            var rr = s % 2 === 0 ? r : r * 0.45, a = -Math.PI / 2 + s * Math.PI / 5;
            if (s === 0) g.moveTo(x + rr * Math.cos(a), y + rr * Math.sin(a)); else g.lineTo(x + rr * Math.cos(a), y + rr * Math.sin(a));
          }
        }
        g.closePath();
        g.fill();
      }
      g.globalAlpha = 1;
    }

    var mid = n / 2, active = card.Active * 3;

    for (var t = 0; t < card.Targets.length; t += 3) {
      var on = t === active, tx = card.Targets[t], ty = card.Targets[t + 1], robot = card.Targets[t + 2];
      if (on) {
        g.globalAlpha = 0.28;
        g.fillStyle = robot < 0 ? '#ffffff' : colors[robot];
        g.fillRect(ox + tx * cell, oy + (n - 1 - ty) * cell, cell, cell);
        g.globalAlpha = 1;
      }
      symbol(cx(tx), cy(ty), robot, cell * (on ? 0.3 : 0.22), on ? 1 : 0.55);
    }

    // Walls: North 1, East 2, South 4, West 8.
    var wall = cell * 0.16;
    function wallRect(x, y, w, h) { roundRect(x, y, w, h, wall * 0.3, '#5b3a1f'); }
    for (var y = 0; y < n; y++) {
      for (var x = 0; x < n; x++) {
        var f = card.Walls[y * n + x], left = ox + x * cell, top = oy + (n - 1 - y) * cell;
        if (f & 1) wallRect(left - wall / 2, top - wall / 2, cell + wall, wall);
        if (f & 4) wallRect(left - wall / 2, top + cell - wall / 2, cell + wall, wall);
        if (f & 2) wallRect(left + cell - wall / 2, top - wall / 2, wall, cell + wall);
        if (f & 8) wallRect(left - wall / 2, top - wall / 2, wall, cell + wall);
      }
    }

    // Centre block (over its own walls), showing the round's target.
    roundRect(ox + (mid - 1) * cell, oy + (mid - 1) * cell, 2 * cell, 2 * cell, cell * 0.12, '#6a4426');
    roundRect(ox + (mid - 1) * cell + cell * 0.18, oy + (mid - 1) * cell + cell * 0.18, 1.64 * cell, 1.64 * cell, cell * 0.1, '#7d5230');
    symbol(ox + mid * cell, oy + mid * cell, card.Targets[active + 2], cell * 0.5, 1);

    // Robots: the wooden pawn, looking straight ahead.
    for (var r = 0; r < 4; r++) {
      var px = cx(card.Robots[r * 2]), py = cy(card.Robots[r * 2 + 1]), fill = colors[r], u = cell;
      circle(px, py + 0.045 * u, 0.45 * u, mix(fill, '#000000', 0.35));
      circle(px, py, 0.45 * u, fill);
      circle(px, py - 0.03 * u, 0.35 * u, mix(fill, '#000000', 0.2));
      circle(px, py - 0.03 * u, 0.3 * u, mix(fill, '#ffffff', 0.18));
      [-0.115, 0.115].forEach(function (dx) {
        ellipse(px + dx * u, py - 0.05 * u, 0.1 * u, 0.1175 * u, '#ffffff');
        ellipse(px + dx * u, py - 0.05 * u, 0.05 * u, 0.06 * u, '#291708');
      });
    }

    // The result: score + badge on the left, time and streak on the right.
    var rowY = by + B + 104;
    g.textBaseline = 'alphabetic';
    font(108);
    g.fillStyle = GOLD;
    g.fillText(card.Score, 64, rowY);
    var scoreW = g.measureText(card.Score).width;
    if (card.Badge) {
      font(36);
      g.fillStyle = CREAM;
      g.fillText(card.Badge, 64 + scoreW + 20, rowY);
    }
    font(36);
    g.fillStyle = MUTED;
    g.textAlign = 'right';
    g.fillText(card.Detail, W - 64, rowY);

    // Squares (one per move, the robot's colour) and the link.
    font(28);
    var linkW = g.measureText(card.Link).width;
    g.fillText(card.Link, W - 64, rowY + 84);
    g.textAlign = 'left';
    var room = W - 128 - linkW - 40, gap = 10, count = Math.max(1, card.Moves.length);
    var size = Math.min(44, (room + gap) / count - gap);
    card.Moves.forEach(function (robot, k) {
      var sx = 64 + k * (size + gap), sy = rowY + 74 - size / 2;
      roundRect(sx, sy, size, size, size * 0.2, mix(colors[robot], '#000000', 0.3));
      roundRect(sx, sy, size, size - Math.max(3, size / 8), size * 0.2, colors[robot]);
    });

    // A Blob made now (toBlob is async: the click's permission could run out meanwhile).
    var bytes = atob(canvas.toDataURL('image/png').split(',')[1]);
    var buffer = new Uint8Array(bytes.length);
    for (var b = 0; b < bytes.length; b++) buffer[b] = bytes.charCodeAt(b);
    var blob = new Blob([buffer], { type: 'image/png' });

    // Phones and tablets only get the system share sheet (it has Copy there). A touchscreen laptop reports a coarse
    // pointer too, and Windows' share sheet has no Copy, so desktops always copy.
    var ua = navigator.userAgent || '';
    var phone = (navigator.userAgentData && navigator.userAgentData.mobile) || /Android|iPhone|iPad|iPod/i.test(ua)
      || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1); // iPads ask for desktop sites
    if (phone && navigator.share && navigator.canShare && typeof File === 'function') {
      var file = new File([blob], 'ricochet-daily.png', { type: 'image/png' });
      if (navigator.canShare({ files: [file] })) {
        navigator.share({ files: [file], text: text }).catch(function (e) {
          if (!e || e.name !== 'AbortError') copyText(); // closing the sheet is fine; a failure copies the text
        });
        return 1;
      }
    }
    // The image alone: with text beside it, many apps paste the text (or nothing) instead of the picture.
    if (window.ClipboardItem && navigator.clipboard && navigator.clipboard.write) {
      navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]).catch(copyText);
      return 2;
    }
    copyText();
    return 3;
  }
});
