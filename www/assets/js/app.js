/* Recura static website — progressive enhancement only (zero dependencies). */
(function () {
  'use strict';

  var root = document.documentElement;

  /* 1. 2-state theme toggle (Dark default <-> Light) */
  var themeButtons = document.querySelectorAll('[data-theme-toggle]');
  var themeColorMeta = document.querySelector('meta[name="theme-color"]');

  function applyTheme(theme) {
    root.setAttribute('data-theme', theme);
    root.style.colorScheme = theme;
    if (themeColorMeta) {
      themeColorMeta.setAttribute('content', theme === 'light' ? '#FAF8F4' : '#161513');
    }
    try {
      window.localStorage.setItem('recura-theme', theme);
    } catch (e) {
      /* Ignore storage restrictions. */
    }
    themeButtons.forEach(function (btn) {
      var isLight = theme === 'light';
      btn.setAttribute('aria-pressed', isLight ? 'true' : 'false');
      var label = isLight ? btn.dataset.labelLight : btn.dataset.labelDark;
      if (label) {
        btn.setAttribute('aria-label', label);
        btn.setAttribute('title', label);
      }
      var textSpan = btn.querySelector('[data-theme-label]');
      if (textSpan) {
        textSpan.textContent = isLight ? btn.dataset.shortLight : btn.dataset.shortDark;
      }
    });
  }

  themeButtons.forEach(function (btn) {
    btn.addEventListener('click', function () {
      var next = root.getAttribute('data-theme') === 'light' ? 'dark' : 'light';
      applyTheme(next);
    });
  });
  applyTheme(root.getAttribute('data-theme') === 'light' ? 'light' : 'dark');

  /* 2. Mobile navigation drawer */
  var menuToggle = document.querySelector('[data-menu-toggle]');
  var navDrawer = document.getElementById('mobile-menu');

  function setMenuOpen(open) {
    if (!menuToggle || !navDrawer) return;
    menuToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    navDrawer.hidden = !open;
    document.body.classList.toggle('menu-open', open);
  }

  if (menuToggle && navDrawer) {
    menuToggle.addEventListener('click', function () {
      setMenuOpen(navDrawer.hidden);
    });
    navDrawer.addEventListener('click', function (ev) {
      if (ev.target.closest('a')) {
        setMenuOpen(false);
      }
    });
    document.addEventListener('keydown', function (ev) {
      if (ev.key === 'Escape' && !navDrawer.hidden) {
        setMenuOpen(false);
        menuToggle.focus();
      }
    });
  }

  /* 3. Interactive Dashboard Privacy Mode toggle (blur amounts) */
  var privacyBtn = document.querySelector('[data-privacy-toggle]');
  var appFrame = document.querySelector('[data-app-frame]');

  if (privacyBtn && appFrame) {
    privacyBtn.addEventListener('click', function () {
      var isPrivate = appFrame.classList.toggle('is-private');
      privacyBtn.setAttribute('aria-pressed', isPrivate ? 'true' : 'false');
      var stateEl = privacyBtn.querySelector('[data-privacy-state]');
      if (stateEl) {
        stateEl.textContent = isPrivate ? privacyBtn.dataset.on : privacyBtn.dataset.off;
      }
    });
  }

  /* 4. Interactive Dashboard currency switcher (pre-formatted exact strings, zero float math) */
  var currencyBtns = document.querySelectorAll('[data-currency]');
  var amountNodes = document.querySelectorAll('[data-eur]');

  if (currencyBtns.length && amountNodes.length) {
    currencyBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        var code = btn.dataset.currency;
        currencyBtns.forEach(function (b) {
          var active = b === btn;
          b.setAttribute('aria-pressed', active ? 'true' : 'false');
          b.classList.toggle('is-active', active);
        });
        amountNodes.forEach(function (node) {
          var val = node.dataset[code];
          if (val) node.textContent = val;
        });
      });
    });
  }

  /* 5. Catalog category filter */
  var filterBtns = document.querySelectorAll('[data-filter]');
  var catalogItems = document.querySelectorAll('[data-category]');

  if (filterBtns.length && catalogItems.length) {
    filterBtns.forEach(function (btn) {
      btn.addEventListener('click', function () {
        var target = btn.dataset.filter;
        filterBtns.forEach(function (b) {
          var active = b === btn;
          b.setAttribute('aria-pressed', active ? 'true' : 'false');
          b.classList.toggle('is-active', active);
        });
        catalogItems.forEach(function (item) {
          item.hidden = target !== 'all' && item.dataset.category !== target;
        });
      });
    });
  }

  /* 6. Copy code blocks */
  var copyBtns = document.querySelectorAll('[data-copy-target]');
  copyBtns.forEach(function (btn) {
    btn.addEventListener('click', function () {
      var target = document.getElementById(btn.dataset.copyTarget);
      if (!target) return;
      var text = target.textContent || '';
      var labelEl = btn.querySelector('[data-copy-label]') || btn;
      var original = btn.dataset.original || labelEl.textContent;
      btn.dataset.original = original;

      function markCopied() {
        labelEl.textContent = btn.dataset.copied || 'Copied';
        btn.classList.add('is-copied');
        window.setTimeout(function () {
          labelEl.textContent = original;
          btn.classList.remove('is-copied');
        }, 1800);
      }

      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(text).then(markCopied).catch(function () {
          fallbackCopy(text, markCopied);
        });
      } else {
        fallbackCopy(text, markCopied);
      }
    });
  });

  function fallbackCopy(text, done) {
    var area = document.createElement('textarea');
    area.value = text;
    area.setAttribute('readonly', '');
    area.style.position = 'fixed';
    area.style.opacity = '0';
    document.body.appendChild(area);
    area.select();
    try {
      document.execCommand('copy');
      done();
    } catch (e) {
      /* Ignore copy failure in restricted contexts. */
    }
    document.body.removeChild(area);
  }

  /* 7. Highlight active section in Docs sidebar TOC */
  var tocLinks = document.querySelectorAll('.docs-toc a[href^="#"]');
  if (tocLinks.length && 'IntersectionObserver' in window) {
    var map = new Map();
    tocLinks.forEach(function (link) {
      var id = link.getAttribute('href').slice(1);
      var sec = document.getElementById(id);
      if (sec) map.set(sec, link);
    });
    var observer = new IntersectionObserver(
      function (entries) {
        entries.forEach(function (entry) {
          if (entry.isIntersecting) {
            tocLinks.forEach(function (l) {
              l.removeAttribute('aria-current');
            });
            var activeLink = map.get(entry.target);
            if (activeLink) activeLink.setAttribute('aria-current', 'true');
          }
        });
      },
      { rootMargin: '-18% 0px -70% 0px', threshold: 0 }
    );
    map.forEach(function (_, sec) {
      observer.observe(sec);
    });
  }
})();
