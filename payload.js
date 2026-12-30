(function () {
  var VERSION = 2;
  var TOKEN = '__OSK_KO_TOKEN__';
  var API = 'http://127.0.0.1:8793';

  // Only ever act on the real Steam on-screen keyboard page.
  if (!document.querySelector('[data-key="VKMove"],[data-key="VKPaste"],[data-key="SwitchKeys_Steam"]')) {
    return 'skip';
  }

  if (window.__oskKo && window.__oskKo.version === VERSION && window.__oskKo.token === TOKEN) {
    return 'already';
  }

  if (window.__oskKoCleanup) {
    try { window.__oskKoCleanup(); } catch (e) {}
  }

  install();
  return 'installed';

  function install() {
    // Clean up labels injected by the old 1.x payload if this page never reloaded.
    try { if (window.__sixUiCleanup) window.__sixUiCleanup(); } catch (e) {}

    var LATIN = {
      q: 'ㅂ', w: 'ㅈ', e: 'ㄷ', r: 'ㄱ', t: 'ㅅ', y: 'ㅛ', u: 'ㅕ', i: 'ㅑ', o: 'ㅐ', p: 'ㅔ',
      a: 'ㅁ', s: 'ㄴ', d: 'ㅇ', f: 'ㄹ', g: 'ㅎ', h: 'ㅗ', j: 'ㅓ', k: 'ㅏ', l: 'ㅣ',
      z: 'ㅋ', x: 'ㅌ', c: 'ㅊ', v: 'ㅍ', b: 'ㅠ', n: 'ㅜ', m: 'ㅡ'
    };
    var SHIFT = { Q: 'ㅃ', W: 'ㅉ', E: 'ㄸ', R: 'ㄲ', T: 'ㅆ', O: 'ㅒ', P: 'ㅖ' };
    var BASE = ';position:absolute;inset:0;z-index:99;display:flex;align-items:center;justify-content:center;' +
               'font-family:"Malgun Gothic",sans-serif;font-weight:700;font-size:18px;pointer-events:none;' +
               'color:var(--oskko-label-color,#18E215);text-shadow:var(--oskko-label-shadow,none)';

    var css = 'body.oskko-ko [data-key]{position:relative}';
    for (var lk in LATIN) {
      css += 'body.oskko-ko [data-key="' + lk + '"] span{visibility:hidden!important}';
      css += 'body.oskko-ko [data-key="' + lk + '"]::after{content:"' + LATIN[lk] + '"' + BASE + '}';
    }
    for (var sk in SHIFT) {
      var skl = sk.toLowerCase();
      css += 'body.oskko-ko.oskko-shift [data-key="' + skl + '"]::after,' +
             'body.oskko-ko.oskko-caps [data-key="' + skl + '"]::after{content:"' + SHIFT[sk] + '"}';
    }
    css += 'body.oskko-ui [data-key=" "]{position:relative}';
    css += '.oskko-ind{position:absolute;right:8px;top:calc(50% + 5px);transform:translateY(-50%);z-index:999;' +
           'display:flex;align-items:center;gap:6px;pointer-events:none;font-family:"Malgun Gothic",sans-serif;' +
           'color:var(--oskko-ind-fg,#0b1a0b)}';
    css += '.oskko-badge{display:inline-block;width:18px;height:18px;line-height:18px;text-align:center;' +
           'border-radius:50%;background:var(--oskko-ind-fg,#0b1a0b);color:var(--oskko-ind-bg,#ffffff);' +
           'font-family:"Segoe UI",Arial,sans-serif;font-size:8px;font-weight:700;letter-spacing:0}';
    css += '.oskko-hint{font-size:9px;font-weight:600;opacity:.9;text-shadow:var(--oskko-label-shadow,none)}';
    css += '.oskko-state{font-size:13px;font-weight:700;min-width:14px;text-align:center;text-shadow:var(--oskko-label-shadow,none)}';

    var style = document.createElement('style');
    style.id = 'oskko-style';
    style.textContent = css;
    try { document.head.appendChild(style); } catch (e) {}

    var comp = null;

    function hookLongPress(c) {
      if (!c || c.__oskkoLongPressHooked) return;
      try {
        var orig = c.LongPressTimerExpired;
        // Extended-key popup (long press) would cover the Hangul labels.
        c.LongPressTimerExpired = function () {};
        c.__oskkoLongPressHooked = true;
        c.__oskkoLongPressOrig = orig;
      } catch (e) {}
    }

    function findComp() {
      var el = document.querySelector('[data-key="q"]');
      if (!el) return null;
      var fk = Object.keys(el).filter(function (k) { return k.indexOf('__reactFiber$') === 0; })[0];
      if (!fk) return null;
      var f = el[fk], d = 0;
      while (f && d < 60) {
        var st = f.stateNode;
        if (st && st.state && st.state.toggleStates) return st;
        f = f.return; d++;
      }
      return null;
    }

    function spaceColors() {
      try {
        var sp = document.querySelector('[data-key=" "]');
        if (!sp) return;
        var s = sp.querySelector('span');
        var fg = s ? getComputedStyle(s).color : null;
        var ch = sp.firstElementChild;
        var bg = ch ? getComputedStyle(ch).backgroundColor : null;
        if (fg && fg !== 'transparent' && fg !== 'rgba(0, 0, 0, 0)') {
          document.body.style.setProperty('--oskko-ind-fg', fg);
        }
        if (bg && bg !== 'transparent' && bg !== 'rgba(0, 0, 0, 0)') {
          document.body.style.setProperty('--oskko-ind-bg', bg);
        }
      } catch (e) {}
    }

    function ensureIndicator() {
      var sp = document.querySelector('[data-key=" "]');
      if (!sp) return;
      var ind = sp.querySelector('.oskko-ind');
      if (!ind) {
        ind = document.createElement('div');
        ind.className = 'oskko-ind';
        ind.innerHTML =
          '<span class="oskko-badge">L1</span><span class="oskko-hint">표시 전환</span>' +
          '<span class="oskko-badge">R1</span><span class="oskko-hint">한/영</span>' +
          '<span class="oskko-state"></span>';
        sp.appendChild(ind);
      }
      var st = ind.querySelector('.oskko-state');
      if (st) st.textContent = document.body.classList.contains('oskko-ko') ? '한' : '영';
    }

    function relabel() {
      if (!comp) comp = findComp();
      hookLongPress(comp);

      var sh = false;
      var caps = false;
      try {
        if (comp && comp.state && comp.state.toggleStates) {
          var ts = comp.state.toggleStates;
          sh = !!(ts.Shift && ts.Shift !== 0);
          caps = !!(ts.CapsLock && ts.CapsLock !== 0);
        }
      } catch (e) {}

      try {
        var els = document.querySelectorAll('[data-key]');
        for (var i = 0; i < els.length; i++) {
          var el = els[i];
          var k = el.getAttribute('data-key');
          if (!k) continue;
          var isLetter = k.length === 1 && /[A-Za-z]/.test(k);
          var isSpace = k === ' ';
          if (!isLetter && !isSpace) continue;
          var sp = el.querySelector('span');
          if (!sp) continue;
          var cs = getComputedStyle(sp);
          var col = cs.color;
          if (!col || col === 'transparent' || col === 'rgba(0, 0, 0, 0)') {
            var fill = cs.getPropertyValue('-webkit-text-fill-color');
            if (fill && fill !== 'transparent' && fill !== 'rgba(0, 0, 0, 0)') col = fill;
          }
          if (col && col !== 'transparent' && col !== 'rgba(0, 0, 0, 0)') {
            el.style.setProperty('--oskko-label-color', col);
          }
          var shadow = cs.textShadow;
          if (shadow && shadow !== 'none') {
            el.style.setProperty('--oskko-label-shadow', shadow);
          }
        }
      } catch (e) {}

      try { document.body.classList.toggle('oskko-shift', sh); } catch (e) {}
      try { document.body.classList.toggle('oskko-caps', caps); } catch (e) {}
      try { spaceColors(); } catch (e) {}
      try { ensureIndicator(); } catch (e) {}
    }

    var flipAt = 0;

    function setKoreanState(korean) {
      try { document.body.classList.toggle('oskko-ko', !!korean); } catch (e) {}
    }

    function toggleHangul() {
      flipAt = Date.now();
      var next = true;
      try { next = !document.body.classList.contains('oskko-ko'); } catch (e) {}
      setKoreanState(next);
      try {
        fetch(API + '/hangul?t=' + TOKEN, { cache: 'no-store' })
          .then(function (r) { return r.json(); })
          .then(function (s) {
            if (s && typeof s.korean === 'boolean') {
              setKoreanState(s.korean);
              flipAt = Date.now();
            }
          })
          .catch(function () {});
      } catch (e) {}
    }

    function syncState() {
      if (Date.now() - flipAt < 900) return;
      try {
        fetch(API + '/state?t=' + TOKEN, { cache: 'no-store' })
          .then(function (r) { return r.json(); })
          .then(function (s) {
            if (s && typeof s.korean === 'boolean') {
              setKoreanState(s.korean);
            }
          })
          .catch(function () {});
      } catch (e) {}
    }

    function onVgp(e, down) {
      try {
        var d = e.detail || {};
        var b = d.button;
        if (!b) return;
        // L1: flip the displayed state only.
        if (b === 5) {
          e.stopPropagation();
          e.preventDefault();
          if (down) {
            flipAt = Date.now();
            try { document.body.classList.toggle('oskko-ko'); } catch (x) {}
            fetch(API + '/flip?t=' + TOKEN, { cache: 'no-store' }).catch(function () {});
          }
          return;
        }
        // R1: switch the real Windows 한/영 state.
        if (b === 6) {
          e.stopPropagation();
          e.preventDefault();
          if (down) {
            toggleHangul();
          }
          return;
        }
      } catch (x) {}
    }

    var vgpDown = function (e) { onVgp(e, true); };
    var vgpUp = function (e) { onVgp(e, false); };
    document.addEventListener('vgp_onbuttondown', vgpDown, true);
    document.addEventListener('vgp_onbuttonup', vgpUp, true);

    var pending = false;
    var mo = new MutationObserver(function () {
      if (pending) return;
      pending = true;
      setTimeout(function () { pending = false; relabel(); }, 60);
    });
    try { mo.observe(document.body, { childList: true, subtree: true, characterData: true }); } catch (e) {}

    var timer = setInterval(relabel, 120);
    var poll = setInterval(syncState, 250);

    try { document.body.classList.add('oskko-ui'); } catch (e) {}
    syncState();
    relabel();

    window.__oskKo = { version: VERSION, token: TOKEN };
    window.__oskKoCleanup = function () {
      try { mo.disconnect(); } catch (e) {}
      clearInterval(timer);
      clearInterval(poll);
      try {
        if (comp && comp.__oskkoLongPressHooked) {
          comp.LongPressTimerExpired = comp.__oskkoLongPressOrig;
          comp.__oskkoLongPressHooked = false;
        }
      } catch (e) {}
      try {
        document.removeEventListener('vgp_onbuttondown', vgpDown, true);
        document.removeEventListener('vgp_onbuttonup', vgpUp, true);
      } catch (e) {}
      try { document.body.classList.remove('oskko-ui', 'oskko-ko', 'oskko-shift', 'oskko-caps'); } catch (e) {}
      try { var ind = document.querySelector('.oskko-ind'); if (ind) ind.remove(); } catch (e) {}
      try { var st = document.getElementById('oskko-style'); if (st) st.remove(); } catch (e) {}
      window.__oskKo = null;
      window.__oskKoCleanup = null;
    };
  }
})()
