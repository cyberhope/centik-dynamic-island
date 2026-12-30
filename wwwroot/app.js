(() => {
  const send = (cmd, data = {}) => {
    if (window.chrome?.webview) {
      window.chrome.webview.postMessage({ cmd, ...data });
    }
  };

  const state = {
    expanded: false,
    pinned: false,
    activeTab: "overview",
    settings: {
      monitorIndex: 0,
      horizontalOffset: 0,
      accentColor: "auto",
      fontStyle: "neotech",
      compactSize: "medium",
      opacity: 0.96,
      autoStart: false,
      showClockInCompact: true,
      showCpuInCompact: false,
      ambientGlow: true,
      weatherCity: "İstanbul",
      weatherLat: 41.0082,
      weatherLon: 28.9784,
      autoWeatherLocation: false,
      geminiMode: "web",
      geminiApiKey: "",
      geminiModel: "gemini-2.5-flash",
      geminiWebZoom: 0.85,
      geminiHeight: 580,
      geminiWidth: 746,
      autoHideFullscreen: true,
      capsuleNotifications: true,
      wheelVolumeOnCompact: true,
      enableWinNotifications: true,
      suppressWinPopups: true,
      enableLiveLyrics: true,
      lyricsInCompact: false,
      enableProfiles: true,
      enableProcessHunter: true,
      enableImageConverter: true,
      enableRealSpectrum: true,
      enableSongChangePopup: true,
      notchSkin: "obsidian",
      enableWifiDrop: true,
      enableAmbientMixer: true,
      enableVaultSnippets: true,
      enableScreenTime: true,
      enableScreenRecorder: true,
      autoNightDimEnabled: false,
      autoNightTimeHHmm: "23:00",
      autoNightBrightness: 55,
      autoLockIdleMinutes: 0,
      enableBluetoothCapsule: true,
      enableFloatingPip: true,
      widgetControl: false,
      widgetMarket: false,
      widgetForecast: false,
      widgetQuickAi: false,
      widgetAgenda: false,
      widgetNews: false,
      widgetSports: false,
      widgetWellness: false,
      widgetOrder: ["control", "market", "forecast", "quickai", "agenda", "news", "sports", "wellness"],
      widgetNewsCategory: "tech",
      widgetSportsTeam: "Tümü",
      widgetWaterGoal: 8,
      hotkeys: []
    },
    waterCountToday: 0,
    quickAiMode: "translate",
    lastQuickAiAnswer: "",
    eyeRemainSec: 20 * 60,
    eyeTimerPaused: false,
    forecastDays: [],
    btcChange24h: null,
    widgetNewsLoadedAt: 0,
    widgetSportsLoadedAt: 0,
    pendingGemImageB64: null,
    gemBusy: false,
    winNotifHistory: [],
    winNotifPopupOpen: false,
    currentPopupNotif: null,
    songPopupOpen: false,
    btPopupOpen: false,
    btRadioOn: true,
    btDevices: [],
    recordingHotkeyActionId: null,
    _mediaBootSeeded: false,
    micStatus: { hasMic: true, deviceName: "Mikrofon" },
    qrMode: "text",
    wifiShareActive: false,
    wifiShareUrl: "",
    quickSnippets: [],
    vaultHasPin: false,
    vaultUnlockedPin: "",
    screenTime: { totalText: "0 dk", topApps: [] },
    screenRecActive: false,
    screenRecSec: 0,
    lyricsLines: [],
    lyricsTrackKey: "",
    currentLyricText: "",
    convSource: null,
    lastConvertedOutPath: "",
    activeProfile: "normal",
    reminders: [],
    calendarEvents: [],
    calViewYear: new Date().getFullYear(),
    calViewMonth: new Date().getMonth(),
    calSelectedIso: "",
    activeAlarmEventId: null,
    alarmModalOpen: false,
    voiceNotes: [],
    voiceRecording: false,
    voiceElapsedSec: 0,
    rates: { usdTry: 0, eurTry: 0, goldGramTry: 0, btcUsd: 0 },
    lastTrackAlertKey: "",
    media: { hasMedia: false, isPlaying: false, positionSec: 0, durationSec: 0 },
    stats: { cpuPercent: 0, ramPercent: 0, batteryPercent: 100, hasBattery: false, volumePercent: 50 },
    dockApps: [],
    shelfFiles: [],
    clipboard: [],
    todos: [],
    pickedColors: ["#8B5CF6", "#3B82F6", "#10B981", "#F59E0B", "#EC4899"],
    searchResults: [],
    selectedSearchIdx: 0,
    pomoTotalSec: 25 * 60,
    pomoRemainSec: 25 * 60,
    pomoRunning: false,
    pomoLabel: "Odaklanma",
    mirrorStream: null
  };

  const el = (id) => document.getElementById(id);
  const shell = el("notchShell");

  // --- BOUNDS REPORTING TO C# FOR CLICK-THROUGH HIT-TESTING ---
  let boundsRaf = null;
  function reportBounds() {
    const r = shell.getBoundingClientRect();
    send("updateBounds", {
      x: r.left,
      y: r.top,
      width: r.width,
      height: r.height,
      expanded: state.expanded
    });
  }

  function trackTransitionBounds(durationMs = 450) {
    const start = performance.now();
    cancelAnimationFrame(boundsRaf);
    const loop = (now) => {
      reportBounds();
      if (state.expanded && state.activeTab === "gemini" && (now - start) >= 190) {
        syncGeminiWebNow();
      }
      if (now - start < durationMs) {
        boundsRaf = requestAnimationFrame(loop);
      } else if (state.expanded && state.activeTab === "gemini") {
        syncGeminiWebNow();
      }
    };
    boundsRaf = requestAnimationFrame(loop);
  }

  new ResizeObserver(() => reportBounds()).observe(shell);
  shell.addEventListener("transitionend", (e) => {
    if (e.target === shell) {
      reportBounds();
      if (state.expanded && state.activeTab === "gemini") {
        syncGeminiWebNow();
      }
    }
  });

  function getClampedGeminiSize() {
    const maxH = Math.max(400, window.innerHeight - 12);
    const maxW = Math.max(660, window.innerWidth - 20);
    const h = Math.max(360, Math.min(maxH, Number(state.settings.geminiHeight) || 580));
    const w = Math.max(680, Math.min(maxW, Number(state.settings.geminiWidth) || 746));
    return { w, h, maxW, maxH };
  }

  function syncExpandedHeight() {
    const resizeBar = el("notchResizeBar");
    if (state.alarmModalOpen) {
      shell.classList.remove("auto-fit", "gemini-tab-open", "compact");
      shell.classList.add("expanded", "alarm-ringing");
      resizeBar?.classList.add("hidden");
      shell.style.width = "520px";
      shell.style.height = state.alarmHasNote ? "174px" : "154px";
      trackTransitionBounds(480);
      return;
    }

    shell.classList.remove("alarm-ringing");
    if (!state.expanded) {
      shell.classList.remove("auto-fit", "gemini-tab-open");
      shell.style.height = "";
      shell.style.width = "";
      resizeBar?.classList.add("hidden");
      applyHorizShiftCss(state.settings.horizontalOffset || 0);
      return;
    }

    const isGem = state.activeTab === "gemini";
    shell.classList.toggle("gemini-tab-open", isGem);
    resizeBar?.classList.toggle("hidden", !isGem);

    if (state.activeTab === "overview") {
      shell.classList.add("auto-fit");
      shell.style.width = "";
      const maxShellH = Math.min(688, Math.max(440, window.innerHeight - 36));
      const ovPanel = el("tab-overview");
      if (ovPanel) {
        ovPanel.style.maxHeight = `${maxShellH - 60}px`;
      }
      const naturalH = el("expandedView").offsetHeight;
      shell.style.height = `${Math.min(maxShellH, Math.max(220, naturalH))}px`;
    } else if (isGem) {
      shell.classList.remove("auto-fit");
      const { w, h } = getClampedGeminiSize();
      shell.style.width = `${w}px`;
      shell.style.height = `${h}px`;
    } else {
      shell.classList.remove("auto-fit");
      shell.style.width = "";
      const maxTabH = Math.max(340, window.innerHeight - 16);
      const tabHeights = {
        apps: 386,
        search: 388,
        calendar: 378,
        shelf: 348,
        tools: 374,
        settings: 442
      };
      shell.style.height = `${Math.min(maxTabH, tabHeights[state.activeTab] || 304)}px`;
    }
    applyHorizShiftCss(state.settings.horizontalOffset || 0);
    trackTransitionBounds(420);
  }

  // --- ANIMATED IN-NOTCH MODAL CONTROLLER ---
  const IN_NOTCH_MODALS = [
    { id: "appMixerPopover", btnId: "btnToggleMixer", scope: "overview" },
    { id: "btHubPopover", btnId: "btnToggleBtHub", scope: "overview" },
    { id: "lyricsSheetPopover", btnId: "btnToggleLyricsSheet", scope: "overview" },
    { id: "processHunterPopover", btnId: null, scope: "overview" },
    { id: "notifCenterPopover", btnId: "btnNotifCenter", scope: "notif" }
  ];
  const modalCloseTimers = new Map();

  function isNotchModalOpen(modalId) {
    const m = el(modalId);
    return !!(m && !m.classList.contains("hidden") && !m.classList.contains("modal-closing"));
  }

  function syncModalBackdropClasses() {
    const anyOverview = ["appMixerPopover", "btHubPopover", "lyricsSheetPopover", "processHunterPopover"]
      .some((id) => isNotchModalOpen(id));
    const notifOpen = isNotchModalOpen("notifCenterPopover");
    shell.classList.toggle("has-overview-modal", anyOverview);
    shell.classList.toggle("has-notif-modal", notifOpen);
  }

  function openNotchModal(modalId) {
    // Smoothly close any other open in-notch modal first
    IN_NOTCH_MODALS.forEach((item) => {
      if (item.id !== modalId && isNotchModalOpen(item.id)) {
        closeNotchModal(item.id);
      }
    });

    const m = el(modalId);
    if (!m) return;
    if (modalCloseTimers.has(modalId)) {
      clearTimeout(modalCloseTimers.get(modalId));
      modalCloseTimers.delete(modalId);
    }

    m.classList.remove("hidden", "modal-closing");
    // Restart spring entrance animation cleanly
    m.classList.remove("modal-entering");
    void m.offsetWidth;
    m.classList.add("modal-entering");

    const meta = IN_NOTCH_MODALS.find((x) => x.id === modalId);
    if (meta?.btnId) el(meta.btnId)?.classList.add("active");
    syncModalBackdropClasses();
  }

  function closeNotchModal(modalId, immediate = false) {
    const m = el(modalId);
    if (!m || m.classList.contains("hidden")) return;

    const meta = IN_NOTCH_MODALS.find((x) => x.id === modalId);
    if (meta?.btnId) el(meta.btnId)?.classList.remove("active");

    if (modalCloseTimers.has(modalId)) {
      clearTimeout(modalCloseTimers.get(modalId));
      modalCloseTimers.delete(modalId);
    }

    if (immediate) {
      m.classList.remove("modal-entering", "modal-closing");
      m.classList.add("hidden");
      syncModalBackdropClasses();
      return;
    }

    m.classList.remove("modal-entering");
    m.classList.add("modal-closing");
    syncModalBackdropClasses();

    const timer = setTimeout(() => {
      m.classList.remove("modal-closing");
      m.classList.add("hidden");
      modalCloseTimers.delete(modalId);
      syncModalBackdropClasses();
    }, 205);
    modalCloseTimers.set(modalId, timer);
  }

  function toggleNotchModal(modalId, onOpened) {
    if (isNotchModalOpen(modalId)) {
      closeNotchModal(modalId);
      return false;
    }
    openNotchModal(modalId);
    if (onOpened) onOpened();
    return true;
  }

  function closeAllNotchModals(immediate = false) {
    IN_NOTCH_MODALS.forEach((x) => closeNotchModal(x.id, immediate));
  }

  // Click outside an open modal (or press Escape) inside expanded notch to close it smoothly
  shell.addEventListener("pointerdown", (e) => {
    const openItem = IN_NOTCH_MODALS.find((x) => isNotchModalOpen(x.id));
    if (!openItem) return;
    const modalEl = el(openItem.id);
    if (modalEl && modalEl.contains(e.target)) return;
    if (e.target.closest("#btnToggleMixer, #btnToggleBtHub, #btnToggleLyricsSheet, #liveLyricLine, #tileCpuHunter, #btnNotifCenter")) {
      return;
    }
    closeNotchModal(openItem.id);
  });

  window.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      const openItem = IN_NOTCH_MODALS.find((x) => isNotchModalOpen(x.id));
      if (openItem) {
        e.stopPropagation();
        closeNotchModal(openItem.id);
      }
    }
  });

  function setExpanded(exp) {
    state.expanded = exp;
    if (exp && state.winNotifPopupOpen) {
      dismissWinNotifIsland();
    }
    if (exp && state.songPopupOpen) {
      dismissSongChangeIsland();
    }
    if (exp && state.btPopupOpen) {
      dismissBtIsland();
    }
    if (!exp) {
      closeAllNotchModals(true);
      if (state.vaultUnlockedPin) {
        lockVaultUi();
      }
    }
    shell.classList.toggle("expanded", exp);
    shell.classList.toggle("compact", !exp);
    syncExpandedHeight();
    scheduleGeminiWebSync(exp ? 250 : 0);
    if (!exp && state.mirrorStream) {
      stopMirror();
    }
  }

  // --- TOAST ---
  let toastTimer = null;
  let toastHideTimer = null;
  function showToast(msg) {
    const t = el("toastChip");
    clearTimeout(toastTimer);
    clearTimeout(toastHideTimer);
    t.textContent = msg;
    t.classList.remove("hidden", "toast-closing");
    toastTimer = setTimeout(() => {
      t.classList.add("toast-closing");
      toastHideTimer = setTimeout(() => {
        t.classList.remove("toast-closing");
        t.classList.add("hidden");
      }, 180);
    }, 1550);
  }

  const SVG_ICONS = {
    volMute: `<svg class="v-ico" viewBox="0 0 24 24"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><line x1="23" y1="9" x2="17" y2="15"/><line x1="17" y1="9" x2="23" y2="15"/></svg>`,
    volLow: `<svg class="v-ico" viewBox="0 0 24 24"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><path d="M15.54 8.46a5 5 0 0 1 0 7.07"/></svg>`,
    volHigh: `<svg class="v-ico" viewBox="0 0 24 24"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"/><path d="M15.54 8.46a5 5 0 0 1 0 7.07"/><path d="M19.07 4.93a10 10 0 0 1 0 14.14"/></svg>`,
    sun: `<svg viewBox="0 0 24 24" fill="none"><circle cx="12" cy="12" r="4.5" fill="#fbbf24"/><g stroke="#fde047" stroke-width="2" stroke-linecap="round"><path d="M12 2.5v2.2M12 19.3v2.2M4.9 4.9l1.6 1.6M17.5 17.5l1.6 1.6M2.5 12h2.2M19.3 12h2.2M6.5 17.5l-1.6 1.6M19.1 4.9l-1.6 1.6"/></g></svg>`,
    cloudSun: `<svg viewBox="0 0 24 24" fill="none"><circle cx="9.5" cy="9" r="3.8" fill="#fbbf24"/><path d="M9.5 2.8v1.5M4.5 4.8l1.1 1.1M2.8 9.5h1.5M14.2 4.8l-1.1 1.1" stroke="#fde047" stroke-width="1.8" stroke-linecap="round"/><path d="M17.2 19.5H8.5a4.5 4.5 0 0 1-.6-8.96A5.5 5.5 0 0 1 18.4 12a3.8 3.8 0 0 1-1.2 7.5Z" fill="#e2e8f0" fill-opacity="0.92"/></svg>`,
    cloud: `<svg viewBox="0 0 24 24" fill="none"><path d="M17.5 19H8.2a5.2 5.2 0 0 1-.7-10.35A6.2 6.2 0 0 1 19.3 11a4 4 0 0 1-1.8 8Z" fill="#cbd5e1" fill-opacity="0.9"/></svg>`,
    rain: `<svg viewBox="0 0 24 24" fill="none"><path d="M17.4 15.8H8a4.6 4.6 0 0 1-.6-9.15A5.6 5.6 0 0 1 18.3 8.8a3.6 3.6 0 0 1-.9 7Z" fill="#cbd5e1" fill-opacity="0.92"/><g stroke="#38bdf8" stroke-width="2" stroke-linecap="round"><line x1="8.5" y1="18" x2="7.3" y2="21.2"/><line x1="12.5" y1="18" x2="11.3" y2="21.2"/><line x1="16.5" y1="18" x2="15.3" y2="21.2"/></g></svg>`,
    snow: `<svg viewBox="0 0 24 24" fill="none"><path d="M17.4 15.8H8a4.6 4.6 0 0 1-.6-9.15A5.6 5.6 0 0 1 18.3 8.8a3.6 3.6 0 0 1-.9 7Z" fill="#e2e8f0" fill-opacity="0.92"/><g fill="#7dd3fc"><circle cx="8.5" cy="19" r="1.3"/><circle cx="12.5" cy="20.2" r="1.3"/><circle cx="16.5" cy="19" r="1.3"/></g></svg>`,
    storm: `<svg viewBox="0 0 24 24" fill="none"><path d="M17.4 15.2H8a4.6 4.6 0 0 1-.6-9.15A5.6 5.6 0 0 1 18.3 8.2a3.6 3.6 0 0 1-.9 7Z" fill="#94a3b8" fill-opacity="0.94"/><polygon points="13 13 9.2 18.2 12.6 18.2 11.2 22.5 15.8 16.8 12.4 16.8 13 13" fill="#facc15"/></svg>`,
    copy: `<svg class="v-ico" viewBox="0 0 24 24"><rect x="9" y="9" width="13" height="13" rx="2"/><path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1"/></svg>`,
    folder: `<svg class="v-ico" viewBox="0 0 24 24"><path d="M22 19a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5l2 3h9a2 2 0 0 1 2 2z"/></svg>`,
    pin: `<svg class="v-ico" viewBox="0 0 24 24"><line x1="12" y1="17" x2="12" y2="22"/><path d="M5 17h14v-1.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V6h1a2 2 0 0 0 0-4H8a2 2 0 0 0 0 4h1v4.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24Z"/></svg>`,
    close: `<svg class="v-ico" viewBox="0 0 24 24"><line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/></svg>`
  };

  function getVolSvg(vol, muted) {
    if (muted || vol === 0) return SVG_ICONS.volMute;
    if (vol < 45) return SVG_ICONS.volLow;
    return SVG_ICONS.volHigh;
  }

  // --- DYNAMIC ISLAND CAPSULE NOTIFICATIONS ---
  let capsuleTimer = null;
  function showCapsuleAlert({ kind, title, subtitle, thumb }) {
    if (state.settings.capsuleNotifications === false) return;
    const banner = el("compactAlertBanner");
    const ico = el("compactAlertIco");
    if (thumb) {
      ico.innerHTML = `<img src="${thumb}" alt="" />`;
    } else if (kind === "caps") {
      ico.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><path d="m18 15-6-6-6 6"/><line x1="6" y1="19" x2="18" y2="19"/></svg>`;
    } else if (kind === "pin") {
      ico.innerHTML = SVG_ICONS.pin;
    } else if (kind === "alarm") {
      ico.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><circle cx="12" cy="13" r="8"/><path d="M12 9v4l2 2"/><path d="M5 3 2 6M22 6l-3-3"/></svg>`;
    } else {
      ico.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"/></svg>`;
    }
    el("compactAlertTitle").textContent = title || "";
    el("compactAlertSub").textContent = subtitle || "";
    banner.classList.remove("hidden");
    clearTimeout(capsuleTimer);
    capsuleTimer = setTimeout(() => banner.classList.add("hidden"), 2500);
  }

  // --- COMPACT VOLUME HUD & WHEEL GESTURES ---
  let hudTimer = null;
  function showVolumeHud(vol, muted) {
    const hud = el("compactHud");
    el("compactHudIcon").innerHTML = getVolSvg(vol, muted);
    el("compactHudFill").style.width = `${muted ? 0 : vol}%`;
    el("compactHudVal").textContent = muted ? "Sessiz" : `${vol}%`;
    hud.classList.remove("hidden");
    clearTimeout(hudTimer);
    hudTimer = setTimeout(() => hud.classList.add("hidden"), 1400);
  }

  shell.addEventListener("wheel", (e) => {
    // FIXED: When notch is OPEN (expanded), NEVER hijack scrolling to change volume
    // unless cursor is explicitly hovering right over the Volume slider card!
    const overVolumeSlider = !!e.target.closest("#volSliderCard");
    if (state.expanded && !overVolumeSlider) {
      return;
    }
    if (!state.expanded && state.settings.wheelVolumeOnCompact === false) {
      return;
    }
    e.preventDefault();
    const delta = e.deltaY < 0 ? 4 : -4;
    send("stepVolume", { delta });
  }, { passive: false });

  el("compactView").addEventListener("auxclick", (e) => {
    if (e.button === 1) {
      e.preventDefault();
      send("mediaPlayPause");
    }
  });

  // --- NAVIGATION TABS ---
  function switchTab(tabName) {
    closeAllNotchModals(false);
    state.activeTab = tabName;
    send("tabChanged", { tab: tabName });
    document.querySelectorAll(".nav-pill").forEach((b) => {
      b.classList.toggle("active", b.dataset.tab === tabName);
    });
    document.querySelectorAll(".tab-panel").forEach((p) => {
      p.classList.toggle("active", p.id === `tab-${tabName}`);
    });
    syncExpandedHeight();
    scheduleGeminiWebSync(tabName === "gemini" ? 230 : 0);
    if (tabName === "search") {
      send("focusWindow");
      setTimeout(() => el("searchInput").focus(), 40);
    } else if (tabName === "gemini" && (state.settings.geminiMode || "web") === "api") {
      send("focusWindow");
      setTimeout(() => el("gemPromptInput").focus(), 40);
    }
  }

  document.querySelectorAll(".nav-pill").forEach((btn) => {
    btn.addEventListener("click", () => switchTab(btn.dataset.tab));
  });

  el("btnPin").addEventListener("click", () => send("togglePin"));
  el("btnCollapse").addEventListener("click", () => send("collapse"));
  el("btnCaffeineTop").addEventListener("click", () => send("quickAction", { action: "caffeine" }));
  el("btnOpenSettingsWin")?.addEventListener("click", () => send("openSettingsWindow"));

  // --- CLOCK & COMPACT HEADER ---
  function formatTime(sec) {
    if (!Number.isFinite(sec) || sec < 0) sec = 0;
    const m = Math.floor(sec / 60);
    const s = Math.floor(sec % 60);
    return `${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
  }

  const TR_MONTHS = [
    "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
    "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
  ];
  const TR_SHORT_DAYS = ["Paz", "Pzt", "Sal", "Çarş", "Perş", "Cum", "Cmt"];

  function updateClockAndCompact() {
    const now = new Date();
    const hh = String(now.getHours()).padStart(2, "0");
    const mm = String(now.getMinutes()).padStart(2, "0");
    const ss = String(now.getSeconds()).padStart(2, "0");
    const hhmm = `${hh}:${mm}`;

    const dayNum = now.getDate();
    const monthName = TR_MONTHS[now.getMonth()];
    const yearNum = now.getFullYear();
    const shortDay = TR_SHORT_DAYS[now.getDay()];

    el("clockBigText").innerHTML = `${hhmm}<span class="big-sec">:${ss}</span>`;
    el("dateDayText").textContent = `${dayNum} ${monthName} • ${now.toLocaleDateString("tr-TR", { weekday: "long" })}`;

    const compactDateStr = `${dayNum} ${monthName} ${yearNum} • ${shortDay}`;

    el("compactClockHM").textContent = hhmm;
    el("compactClockSec").textContent = `:${ss}`;

    const m = state.media;
    const artWrap = el("compactArtWrap");
    const idleDot = el("compactIdleDot");
    const primary = el("compactPrimaryText");
    const weatherBadge = el("compactWeatherBadge");
    const liveClock = el("compactLiveClock");
    const eq = el("compactEq");
    const statTxt = el("compactStatText");

    const hasActiveMedia = !!(m.hasMedia && m.title);

    if (hasActiveMedia) {
      primary.classList.add("is-media");
      weatherBadge.classList.add("hidden");
      if (m.thumbnailBase64) {
        el("compactArt").src = m.thumbnailBase64;
        artWrap.classList.remove("hidden");
        idleDot.classList.add("hidden");
      } else {
        artWrap.classList.add("hidden");
        idleDot.classList.remove("hidden");
      }
      if (state.settings.enableLiveLyrics !== false && state.settings.lyricsInCompact && m.isPlaying && state.currentLyricText) {
        primary.textContent = `♪ ${state.currentLyricText}`;
      } else {
        primary.textContent = m.artist ? `${m.title} • ${m.artist}` : m.title;
      }
      eq.classList.toggle("hidden", !m.isPlaying);
      liveClock.classList.toggle("hidden", m.isPlaying || state.pomoRunning);
      statTxt.classList.add("hidden");
    } else {
      // IDLE STATE: Date + Mini Graphical Weather on left, Live HH:MM:SS clock on right!
      primary.classList.remove("is-media");
      artWrap.classList.add("hidden");
      idleDot.classList.remove("hidden");
      eq.classList.add("hidden");

      primary.textContent = compactDateStr;
      weatherBadge.classList.toggle("hidden", !state.hasWeatherLoaded);
      liveClock.classList.toggle("hidden", !state.settings.showClockInCompact);

      if (state.settings.showCpuInCompact && !state.pomoRunning) {
        statTxt.classList.remove("hidden");
        statTxt.textContent = `${state.stats.cpuPercent}%`;
      } else {
        statTxt.classList.add("hidden");
      }
    }
  }

  setInterval(updateClockAndCompact, 200);

  setInterval(() => {
    // Smooth local timeline interpolation between 1s C# ticks
    if (state.media.hasMedia && state.media.isPlaying && state.media.durationSec > 0) {
      state.media.positionSec = Math.min(state.media.durationSec, state.media.positionSec + 0.5);
      renderMediaTimeline();
    }
  }, 500);

  // --- AMBIENT COLOR EXTRACTION FROM ALBUM ART ---
  let lastSampledSrc = "";
  function extractAmbientColor(dataUrl) {
    if (!dataUrl || dataUrl === lastSampledSrc) return;
    lastSampledSrc = dataUrl;
    const img = new Image();
    img.onload = () => {
      try {
        const canvas = el("colorSampler");
        const ctx = canvas.getContext("2d", { willReadFrequently: true });
        ctx.drawImage(img, 0, 0, 24, 24);
        const data = ctx.getImageData(0, 0, 24, 24).data;
        let rSum = 0, gSum = 0, bSum = 0, count = 0;
        for (let i = 0; i < data.length; i += 4) {
          const r = data[i], g = data[i + 1], b = data[i + 2];
          const max = Math.max(r, g, b), min = Math.min(r, g, b);
          if (max > 45 && max < 245 && (max - min) > 22) {
            rSum += r; gSum += g; bSum += b; count++;
          }
        }
        if (count > 10) {
          const rr = Math.round(rSum / count);
          const gg = Math.round(gSum / count);
          const bb = Math.round(bSum / count);
          document.documentElement.style.setProperty("--ambient-rgb", `${rr}, ${gg}, ${bb}`);
          if (state.settings.accentColor === "auto") {
            document.documentElement.style.setProperty("--accent", `rgb(${rr}, ${gg}, ${bb})`);
            document.documentElement.style.setProperty("--accent-rgb", `${rr}, ${gg}, ${bb}`);
          }
        }
      } catch {}
    };
    img.src = dataUrl;
  }

  // --- MEDIA RENDER & CONTROLS ---
  function renderMediaTimeline() {
    const m = state.media;
    el("timeCurrent").textContent = formatTime(m.positionSec);
    el("timeTotal").textContent = formatTime(m.durationSec);
    const pct = m.durationSec > 0 ? Math.min(100, (m.positionSec / m.durationSec) * 100) : 0;
    el("progressFill").style.width = `${pct}%`;
    syncActiveLyricLine();
  }

  function renderMedia(m) {
    state.media = m || { hasMedia: false };
    if (!m || !m.hasMedia) {
      el("mediaSourceBadge").textContent = "Medya Bekleniyor";
      el("mediaTitle").textContent = "Şu anda medya çalmıyor";
      el("mediaArtist").textContent = "Spotify, YouTube veya tarayıcıdan bir içerik açın";
      el("mediaArt").classList.add("hidden");
      el("albumPlaceholder").classList.remove("hidden");
      el("mediaBgBlur").style.backgroundImage = "none";
      el("expandedEq").classList.add("hidden");
      el("iconPlay").classList.remove("hidden");
      el("iconPause").classList.add("hidden");
      el("timeCurrent").textContent = "00:00";
      el("timeTotal").textContent = "00:00";
      el("progressFill").style.width = "0%";
      el("liveLyricLine")?.classList.add("hidden");
      el("btnToggleLyricsSheet")?.classList.add("hidden");
      state.currentLyricText = "";
      state.lastTrackAlertKey = "";
      state._mediaBootSeeded = true;
      return;
    }

    fetchLyricsIfNeeded(m.title, m.artist);

    el("mediaSourceBadge").textContent = m.sourceApp || "Medya";
    el("mediaTitle").textContent = m.title || "Bilinmeyen Parça";
    el("mediaArtist").textContent = m.artist || m.album || "Sanatçı";
    el("expandedEq").classList.toggle("hidden", !m.isPlaying);
    el("iconPlay").classList.toggle("hidden", m.isPlaying);
    el("iconPause").classList.toggle("hidden", !m.isPlaying);

    // Top Drop-Down "New Song" Notification Card whenever track changes (or newly starts playing) while closed
    const trackKey = `${m.title || ""}|${m.artist || ""}`;
    if (!state._mediaBootSeeded) {
      state._mediaBootSeeded = true;
      if (m.title) state.lastTrackAlertKey = trackKey;
    } else if (m.isPlaying && m.title && state.lastTrackAlertKey !== trackKey) {
      state.lastTrackAlertKey = trackKey;
      if (!state.expanded && !state.alarmModalOpen) {
        if (state.settings.enableSongChangePopup !== false) {
          showSongChangeIsland(m);
        } else {
          showCapsuleAlert({
            kind: "media",
            title: m.artist ? `${m.title} — ${m.artist}` : m.title,
            subtitle: m.sourceApp || "Şimdi Çalıyor",
            thumb: m.thumbnailBase64 || null
          });
        }
      }
    } else if (m.title && !state.lastTrackAlertKey) {
      state.lastTrackAlertKey = trackKey;
    }

    if (m.thumbnailBase64) {
      el("mediaArt").src = m.thumbnailBase64;
      el("mediaArt").classList.remove("hidden");
      el("albumPlaceholder").classList.add("hidden");
      el("mediaBgBlur").style.backgroundImage = `url("${m.thumbnailBase64}")`;
      extractAmbientColor(m.thumbnailBase64);
    } else {
      el("mediaArt").classList.add("hidden");
      el("albumPlaceholder").classList.remove("hidden");
      el("mediaBgBlur").style.backgroundImage = "none";
    }

    renderMediaTimeline();
  }

  el("btnPlayPause").addEventListener("click", () => send("mediaPlayPause"));
  el("btnNext").addEventListener("click", () => send("mediaNext"));
  el("btnPrev").addEventListener("click", () => send("mediaPrev"));
  el("progressTrack").addEventListener("click", (e) => {
    if (!state.media.hasMedia || state.media.durationSec <= 0) return;
    const rect = e.currentTarget.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
    const targetSec = ratio * state.media.durationSec;
    state.media.positionSec = targetSec;
    renderMediaTimeline();
    send("mediaSeek", { seconds: targetSec });
  });

  // --- VOLUME, BRIGHTNESS & SYSTEM TELEMETRY ---
  let draggingVol = false;
  let draggingBright = false;

  el("volSlider").addEventListener("pointerdown", () => { draggingVol = true; });
  window.addEventListener("pointerup", () => { draggingVol = false; draggingBright = false; });

  el("volSlider").addEventListener("input", (e) => {
    const val = Number(e.target.value);
    el("volLabel").textContent = `${val}%`;
    send("setVolume", { value: val });
  });
  el("btnMute").addEventListener("click", () => send("toggleMute"));

  el("brightSlider").addEventListener("pointerdown", () => { draggingBright = true; });
  el("brightSlider").addEventListener("input", (e) => {
    const val = Number(e.target.value);
    el("brightLabel").textContent = `${val}%`;
    send("setBrightness", { value: val });
  });

  function formatSpeed(kbps) {
    if (kbps >= 1024) return `${(kbps / 1024).toFixed(1)} MB/s`;
    if (kbps >= 10) return `${Math.round(kbps)} KB/s`;
    return `${kbps.toFixed(1)} KB/s`;
  }

  // Rolling 24-sample history for smooth live network traffic sparkline
  const NET_SAMPLES = 24;
  const netHistoryDown = new Array(NET_SAMPLES).fill(0);
  const netHistoryUp = new Array(NET_SAMPLES).fill(0);

  function buildSparkPath(values, maxVal, width = 120, height = 22) {
    const step = width / (values.length - 1);
    const padTop = 2.5;
    const padBot = 1.5;
    const usableH = height - padTop - padBot;
    return values
      .map((v, idx) => {
        const x = (idx * step).toFixed(1);
        const norm = Math.min(1, Math.max(0, v / maxVal));
        const y = (height - padBot - norm * usableH).toFixed(1);
        return `${idx === 0 ? "M" : "L"}${x},${y}`;
      })
      .join(" ");
  }

  function applyLoadLevel(barEl, valEl, pct) {
    const warn = pct >= 76 && pct < 90;
    const high = pct >= 90;
    barEl.classList.toggle("warn", warn);
    barEl.classList.toggle("high", high);
    valEl.classList.toggle("warn", warn);
    valEl.classList.toggle("high", high);
  }

  function renderStats(s) {
    state.stats = s;

    // CPU Tile
    el("statCpu").textContent = `${s.cpuPercent}%`;
    el("barCpu").style.width = `${s.cpuPercent}%`;
    applyLoadLevel(el("barCpu"), el("statCpu"), s.cpuPercent);
    el("statCpuSub").textContent = `${s.cpuCores || "--"} çekirdek • ${s.uptimeText || "--"}`;

    // RAM Tile
    el("statRam").textContent = `${s.ramPercent}%`;
    el("barRam").style.width = `${s.ramPercent}%`;
    applyLoadLevel(el("barRam"), el("statRam"), s.ramPercent);
    const usedStr = Number(s.ramUsedGb || 0).toFixed(1);
    const totStr = Number(s.ramTotalGb || 0).toFixed(1);
    el("statRamSub").textContent = `${usedStr} / ${totStr} GB`;

    // DISK Tile
    el("statDisk").textContent = `${s.diskPercent}%`;
    el("barDisk").style.width = `${s.diskPercent}%`;
    applyLoadLevel(el("barDisk"), el("statDisk"), s.diskPercent);
    if (s.diskTotalGb > 0) {
      el("statDiskSub").textContent = `${Number(s.diskFreeGb || 0).toFixed(1)} GB boş / ${s.diskTotalGb} GB`;
    } else {
      el("statDiskSub").textContent = "Yerel Disk (C:)";
    }

    // NETWORK Live Sparkline Tile
    netHistoryDown.push(Math.max(0, s.netDownKbps || 0));
    if (netHistoryDown.length > NET_SAMPLES) netHistoryDown.shift();
    netHistoryUp.push(Math.max(0, s.netUpKbps || 0));
    if (netHistoryUp.length > NET_SAMPLES) netHistoryUp.shift();

    // Use soft logarithmic/adaptive ceiling so both light browsing (20 KB/s) and heavy downloads (10 MB/s) look lively
    const peak = Math.max(32, ...netHistoryDown, ...netHistoryUp);
    const downLine = buildSparkPath(netHistoryDown, peak, 120, 22);
    const upLine = buildSparkPath(netHistoryUp, peak, 120, 22);
    el("netSparkDownLine").setAttribute("d", downLine);
    el("netSparkUpLine").setAttribute("d", upLine);
    el("netSparkArea").setAttribute("d", `${downLine} L120,22 L0,22 Z`);

    el("statNetDown").textContent = formatSpeed(s.netDownKbps || 0);
    el("statNetUp").textContent = formatSpeed(s.netUpKbps || 0);

    if (s.hasBattery) {
      el("netLiveDot").textContent = `${s.netType || "Ağ"} • ${s.isCharging ? "⚡" : ""}${s.batteryPercent}%`;
    } else {
      el("netLiveDot").textContent = s.netType || "Ethernet";
    }

    if (!draggingVol) {
      el("volSlider").value = s.isMuted ? 0 : s.volumePercent;
      el("volLabel").textContent = s.isMuted ? "Sessiz" : `${s.volumePercent}%`;
      el("btnMute").innerHTML = getVolSvg(s.volumePercent, s.isMuted);
    }
    if (!draggingBright) {
      el("brightSlider").value = s.brightnessPercent;
      el("brightLabel").textContent = `${s.brightnessPercent}%`;
    }

    syncCaffeineUi(s.caffeineActive);
  }

  function syncCaffeineUi(active) {
    el("btnCaffeineTop").classList.toggle("active", active);
    el("qaCaffeineChip").classList.toggle("active", active);
    el("compactCaffeineDot").classList.toggle("hidden", !active);
    el("nwBtnCaf")?.classList.toggle("active", active);
    if (el("nwLblCaf")) el("nwLblCaf").textContent = active ? "Açık" : "Kapalı";
  }

  // --- LIVE WEATHER (Open-Meteo Free API, No Key Required) ---
  const weatherCodeMap = {
    0: [SVG_ICONS.sun, "Açık"],
    1: [SVG_ICONS.cloudSun, "Az Bulutlu"],
    2: [SVG_ICONS.cloudSun, "Parçalı Bulutlu"],
    3: [SVG_ICONS.cloud, "Çok Bulutlu"],
    45: [SVG_ICONS.cloud, "Sisli"],
    48: [SVG_ICONS.cloud, "Yoğun Sis"],
    51: [SVG_ICONS.rain, "Çiseleme"],
    53: [SVG_ICONS.rain, "Hafif Yağmur"],
    61: [SVG_ICONS.rain, "Yağmurlu"],
    63: [SVG_ICONS.rain, "Kuvvetli Yağmur"],
    65: [SVG_ICONS.rain, "Sağanak Yağış"],
    71: [SVG_ICONS.snow, "Hafif Kar"],
    73: [SVG_ICONS.snow, "Kar Yağışlı"],
    75: [SVG_ICONS.snow, "Yoğun Kar"],
    80: [SVG_ICONS.rain, "Yer Yer Sağanak"],
    95: [SVG_ICONS.storm, "Gök Gürültülü Fırtına"]
  };

  async function refreshWeather() {
    const { weatherLat, weatherLon, weatherCity } = state.settings;
    el("weatherCityLbl").textContent = weatherCity || "İstanbul";
    if (el("nwForecastCity")) el("nwForecastCity").textContent = weatherCity || "İstanbul";
    try {
      const url = `https://api.open-meteo.com/v1/forecast?latitude=${weatherLat}&longitude=${weatherLon}&current_weather=true&daily=weathercode,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=5`;
      const res = await fetch(url);
      if (!res.ok) return;
      const data = await res.json();
      if (data.current_weather) {
        const temp = Math.round(data.current_weather.temperature);
        const code = data.current_weather.weathercode;
        const [icoSvg, desc] = weatherCodeMap[code] || [SVG_ICONS.cloudSun, "Açık / Bulutlu"];
        el("weatherIcon").innerHTML = icoSvg;
        el("weatherTemp").textContent = `${temp}°C`;
        el("weatherDesc").textContent = `${desc} • Rüzgar ${Math.round(data.current_weather.windspeed)} km/s`;

        // Sync mini graphical weather badge in idle compact notch
        state.hasWeatherLoaded = true;
        el("compactWeatherIco").innerHTML = icoSvg;
        el("compactWeatherTemp").textContent = `${temp}°`;
        el("compactWeatherBadge").title = `${weatherCity || "İstanbul"}: ${temp}°C • ${desc}`;
        updateClockAndCompact();
        reportBounds();
      }
      if (data.daily && Array.isArray(data.daily.time)) {
        const dayNames = ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"];
        state.forecastDays = data.daily.time.slice(0, 5).map((iso, i) => {
          const d = new Date(`${iso}T12:00:00`);
          const lbl = i === 0 ? "Bugün" : dayNames[d.getDay()];
          const wCode = data.daily.weathercode?.[i] ?? 1;
          const [ico] = weatherCodeMap[wCode] || [SVG_ICONS.cloudSun];
          const tMax = Math.round(data.daily.temperature_2m_max?.[i] ?? 0);
          const tMin = Math.round(data.daily.temperature_2m_min?.[i] ?? 0);
          const rain = Math.round(data.daily.precipitation_probability_max?.[i] ?? 0);
          return { lbl, ico, tMax, tMin, rain };
        });
        renderForecastWidget();
      }
    } catch {
      el("weatherDesc").textContent = "Çevrimdışı";
    }
  }

  setInterval(refreshWeather, 15 * 60 * 1000);
  setInterval(() => {
    if (state.settings.autoWeatherLocation) {
      send("autoDetectWeatherLocation");
    }
  }, 2 * 60 * 60 * 1000);

  el("btnAutoLocInline")?.addEventListener("click", (e) => {
    e.stopPropagation();
    showToast("Mevcut konumunuz algılanıyor...");
    send("autoDetectWeatherLocation");
  });

  // --- TAB 2: DOCK APPS & QUICK SYSTEM ACTIONS ---
  function renderDock(apps) {
    state.dockApps = apps || [];
    const grid = el("dockGrid");
    grid.innerHTML = "";

    state.dockApps.forEach((app) => {
      const tile = document.createElement("div");
      tile.className = "dock-item";
      tile.title = app.path;

      if (app.iconBase64) {
        const frame = document.createElement("div");
        frame.className = "dock-icon-frame";
        const img = document.createElement("img");
        img.className = "dock-icon";
        img.src = app.iconBase64;
        frame.appendChild(img);
        tile.appendChild(frame);
      } else {
        const fb = document.createElement("div");
        fb.className = "dock-fallback";
        fb.textContent = (app.name || "?")[0].toUpperCase();
        tile.appendChild(fb);
      }

      const lbl = document.createElement("div");
      lbl.className = "dock-name";
      lbl.textContent = app.name;
      tile.appendChild(lbl);

      const del = document.createElement("button");
      del.className = "dock-remove";
      del.textContent = "✕";
      del.title = "Kaldır";
      del.addEventListener("click", (ev) => {
        ev.stopPropagation();
        send("removeDockApp", { id: app.id });
      });
      tile.appendChild(del);

      tile.addEventListener("click", () => {
        send("launchPath", { path: app.path, args: app.arguments || "" });
      });

      grid.appendChild(tile);
    });

    // Interactive "+ Add / Drag-Drop" tile right at the end of the apps grid
    const addTile = document.createElement("div");
    addTile.className = "dock-item add-tile";
    addTile.title = "Tıkla veya Masaüstünden Kısayol / Uygulama Sürükle";
    addTile.innerHTML = `<div class="add-tile-plus">+</div><div class="dock-name">Ekle / Bırak</div>`;
    addTile.addEventListener("click", () => send("pickDockApp"));
    grid.appendChild(addTile);
  }

  el("btnAddApp").addEventListener("click", () => send("pickDockApp"));
  el("btnQaOcr").addEventListener("click", () => send("runScreenOcr"));
  el("btnQaTopmost").addEventListener("click", () => send("toggleLastWindowTopmost"));

  // Per-App Volume Mixer & Bluetooth Hub Popover in Overview
  el("btnToggleMixer").addEventListener("click", () => {
    toggleNotchModal("appMixerPopover", () => send("getAudioSessions"));
  });
  el("btnCloseMixer").addEventListener("click", () => {
    closeNotchModal("appMixerPopover");
  });
  el("btnSoundOutputs").addEventListener("click", () => send("openSoundSettings"));

  // --- BLUETOOTH DEVICE & HEADPHONE HUB + AIRPODS-STYLE DROP-DOWN CAPSULE ---
  function getBtDeviceSvg(kind) {
    if (kind === "headphones") {
      return `<svg class="v-ico" viewBox="0 0 24 24"><path d="M3 18v-6a9 9 0 0 1 18 0v6"/><path d="M21 19a2 2 0 0 1-2 2h-1a2 2 0 0 1-2-2v-3a2 2 0 0 1 2-2h3zM3 19a2 2 0 0 0 2 2h1a2 2 0 0 0 2-2v-3a2 2 0 0 0-2-2H3z"/></svg>`;
    }
    if (kind === "gamepad") {
      return `<svg class="v-ico" viewBox="0 0 24 24"><rect x="2" y="6" width="20" height="12" rx="4"/><path d="M6 12h4M8 10v4M15 11h.01M18 13h.01"/></svg>`;
    }
    if (kind === "input") {
      return `<svg class="v-ico" viewBox="0 0 24 24"><rect x="6" y="3" width="12" height="18" rx="6"/><line x1="12" y1="7" x2="12" y2="11"/></svg>`;
    }
    if (kind === "phone") {
      return `<svg class="v-ico" viewBox="0 0 24 24"><rect x="5" y="2" width="14" height="20" rx="2"/><line x1="12" y1="18" x2="12.01" y2="18"/></svg>`;
    }
    return `<svg class="v-ico" viewBox="0 0 24 24"><polyline points="6.5 6.5 17.5 17.5 12 23 12 1 17.5 6.5 6.5 17.5"/></svg>`;
  }

  function renderBtHubStatus(payload) {
    if (!payload) return;
    state.btRadioOn = !!payload.radioOn;
    state.btDevices = payload.devices || [];

    const radioBtn = el("btnToggleBtRadio");
    if (!payload.hasAdapter) {
      radioBtn.textContent = "Adaptör Yok";
      radioBtn.disabled = true;
    } else {
      radioBtn.disabled = false;
      radioBtn.textContent = state.btRadioOn ? "Bluetooth: Açık" : "Bluetooth: Kapalı";
      radioBtn.classList.toggle("active", state.btRadioOn);
      el("nwBtnBt")?.classList.toggle("active", state.btRadioOn);
      if (el("nwLblBt")) el("nwLblBt").textContent = state.btRadioOn ? "Açık" : "Kapalı";
    }

    const box = el("btDevicesList");
    box.innerHTML = "";
    if (!payload.hasAdapter) {
      box.innerHTML = `<div class="empty-hint">Bu bilgisayarda aktif bir Bluetooth adaptörü bulunamadı.</div>`;
      return;
    }
    if (state.btDevices.length === 0) {
      box.innerHTML = `<div class="empty-hint">Eşleşmiş Bluetooth cihazı bulunamadı.<br/>"Ayarlar ↗" butonuyla yeni kulaklık veya oyun kolu eşleştirebilirsiniz.</div>`;
      return;
    }

    state.btDevices.forEach((d) => {
      const row = document.createElement("div");
      row.className = "mixer-row";

      const ico = document.createElement("div");
      ico.className = "sr-fallback";
      ico.style.color = d.isConnected ? "#38bdf8" : "var(--text-muted)";
      ico.innerHTML = getBtDeviceSvg(d.kind);

      const info = document.createElement("div");
      info.className = "sr-text";
      info.innerHTML = `<div class="sr-name"></div><div class="sr-sub"></div>`;
      info.querySelector(".sr-name").textContent = d.name;
      const batStr = d.batteryPercent >= 0 ? ` • 🔋 %${d.batteryPercent}` : "";
      info.querySelector(".sr-sub").textContent = (d.isConnected ? "Aktif Bağlantı" : "Eşleşmiş Cihaz") + batStr;

      const statusBadge = document.createElement("span");
      statusBadge.className = "bt-status-dot" + (d.isConnected ? " online" : "");
      statusBadge.textContent = d.isConnected ? "● Bağlı" : "Hazır";

      const actBtn = document.createElement("button");
      actBtn.className = "tiny-btn" + (!d.isConnected ? " accent" : "");
      actBtn.textContent = d.isConnected ? "Yönet" : "Bağlan";
      actBtn.addEventListener("click", () => {
        if (d.isConnected) {
          send("btOpenSettings");
        } else {
          actBtn.textContent = "Bağlanıyor...";
          send("btConnectDevice", { id: d.id });
        }
      });

      row.append(ico, info, statusBadge, actBtn);
      box.appendChild(row);
    });
  }

  el("btnToggleBtHub").addEventListener("click", () => {
    toggleNotchModal("btHubPopover", () => send("btGetStatus"));
  });
  el("btnCloseBtHub").addEventListener("click", () => closeNotchModal("btHubPopover"));
  el("btnOpenWinBt").addEventListener("click", () => send("btOpenSettings"));
  el("btnToggleBtRadio").addEventListener("click", () => {
    send("btToggleRadio", { turnOn: !state.btRadioOn });
  });
  el("btnTestBtCapsule").addEventListener("click", () => {
    closeNotchModal("btHubPopover", true);
    send("collapse");
    setTimeout(() => send("btTestCapsule"), 360);
  });

  let btPopupTimer = null;
  function showBtIslandCapsule(dev, connected) {
    if (state.settings.enableBluetoothCapsule === false || !dev) return;
    if (state.expanded || state.alarmModalOpen) {
      showToast(`🎧 ${dev.name}: ${connected ? "Bağlandı" : "Bağlantı Kesildi"}`);
      if (isNotchModalOpen("btHubPopover")) send("btGetStatus");
      return;
    }

    if (state.winNotifPopupOpen) dismissWinNotifIsland(false);
    if (state.songPopupOpen) dismissSongChangeIsland(false);

    state.btPopupOpen = true;
    send("setPopupCardState", { open: true, suppressExpand: false });
    shell.classList.add("bt-popup-showing");

    const card = el("btIslandCard");
    card.classList.toggle("disconnected", !connected);
    el("btIslandOrb").innerHTML = getBtDeviceSvg(dev.kind || "headphones");
    el("btIslandTag").textContent = connected ? "BLUETOOTH • BAĞLANDI" : "BLUETOOTH • BAĞLANTI KESİLDİ";
    el("btIslandName").textContent = dev.name || "Bluetooth Cihazı";

    const batEl = el("btIslandBattery");
    if (dev.batteryPercent >= 0) {
      batEl.textContent = `🔋 %${dev.batteryPercent}`;
      batEl.classList.remove("hidden");
    } else {
      batEl.classList.add("hidden");
    }

    const kindLabel = dev.kind === "headphones"
      ? "Kablosuz Ses Cihazı"
      : dev.kind === "gamepad"
      ? "Kablosuz Oyun Kolu"
      : dev.kind === "input"
      ? "Kablosuz Fare / Klavye"
      : "Bluetooth Aksesuarı";
    el("btIslandSub").textContent = connected
      ? `${kindLabel} kullanıma hazır`
      : `${kindLabel} bağlantısı ayrıldı`;

    card.classList.remove("hidden");
    trackTransitionBounds(420);

    clearTimeout(btPopupTimer);
    btPopupTimer = setTimeout(() => dismissBtIsland(false), 4200);
  }

  function dismissBtIsland(suppressExpand = false) {
    clearTimeout(btPopupTimer);
    state.btPopupOpen = false;
    el("btIslandCard")?.classList.add("hidden");
    shell.classList.remove("bt-popup-showing");
    send("setPopupCardState", { open: !!(state.winNotifPopupOpen || state.songPopupOpen), suppressExpand });
    trackTransitionBounds(400);
  }

  el("btIslandCard").addEventListener("mouseenter", () => clearTimeout(btPopupTimer));
  el("btIslandCard").addEventListener("mouseleave", () => {
    if (state.btPopupOpen) {
      clearTimeout(btPopupTimer);
      btPopupTimer = setTimeout(() => dismissBtIsland(false), 1600);
    }
  });
  el("btIslandCard").addEventListener("click", (e) => {
    if (e.target.closest("button")) return;
    send("btOpenSettings");
    dismissBtIsland(true);
  });
  el("btnDismissBtIsland").addEventListener("click", (e) => {
    e.stopPropagation();
    dismissBtIsland(true);
  });

  function renderAppAudioSessions(sessions) {
    const list = el("appMixerList");
    list.innerHTML = "";
    if (!sessions || sessions.length === 0) {
      list.innerHTML = `<div class="empty-hint">Şu anda aktif ses çıkaran uygulama bulunamadı.</div>`;
      return;
    }
    sessions.forEach((s) => {
      const row = document.createElement("div");
      row.className = "mixer-row";

      if (s.iconBase64) {
        const img = document.createElement("img");
        img.className = "sr-icon";
        img.src = s.iconBase64;
        row.appendChild(img);
      }

      const nm = document.createElement("div");
      nm.className = "mixer-app-name";
      nm.textContent = s.name;
      row.appendChild(nm);

      const muteBtn = document.createElement("button");
      muteBtn.className = "slider-icon-btn";
      muteBtn.innerHTML = getVolSvg(s.volumePercent, s.isMuted);
      muteBtn.addEventListener("click", () => send("toggleAppMute", { pid: s.processId }));
      row.appendChild(muteBtn);

      const rng = document.createElement("input");
      rng.type = "range";
      rng.min = "0";
      rng.max = "100";
      rng.value = s.isMuted ? "0" : String(s.volumePercent);
      const valLbl = document.createElement("span");
      valLbl.className = "slider-val";
      valLbl.textContent = s.isMuted ? "Sessiz" : `${s.volumePercent}%`;

      rng.addEventListener("input", () => {
        const v = Number(rng.value);
        valLbl.textContent = `${v}%`;
        muteBtn.innerHTML = getVolSvg(v, false);
        send("setAppVolume", { pid: s.processId, value: v });
      });

      row.append(rng, valLbl);
      list.appendChild(row);
    });
  }

  el("tileRamOptimize").addEventListener("click", () => {
    showToast("RAM belleği optimize ediliyor...");
    send("optimizeRam");
  });
  el("tileNetPing").addEventListener("click", () => {
    showToast("Ping ölçülüyor...");
    send("runNetDiag");
  });
  el("overviewWeatherCard").addEventListener("click", () => {
    jumpCalendarToToday();
    switchTab("calendar");
  });

  // --- TOP DROP-DOWN "NEW SONG" NOTIFICATION CARD & REAL AUDIO SPECTRUM ---
  let songPopupTimer = null;
  function showSongChangeIsland(m) {
    if (state.winNotifPopupOpen) dismissWinNotifIsland(false);
    if (state.btPopupOpen) dismissBtIsland(false);
    state.songPopupOpen = true;
    send("setPopupCardState", { open: true, suppressExpand: false });
    shell.classList.add("song-popup-showing");

    const artBox = el("songIslandArtBox");
    if (m.thumbnailBase64) {
      artBox.innerHTML = `<img src="${m.thumbnailBase64}" alt="" />`;
      extractAmbientColor(m.thumbnailBase64);
    } else {
      artBox.innerHTML = `<svg class="v-ico" style="width:24px;height:24px" viewBox="0 0 24 24"><path d="M9 18V5l12-2v13"/><circle cx="6" cy="18" r="3"/><circle cx="18" cy="16" r="3"/></svg>`;
    }

    const src = (m.sourceApp || "ŞİMDİ ÇALIYOR").toUpperCase();
    el("songIslandSource").textContent = `♪ YENİ ŞARKI • ${src}`;
    el("songIslandTitle").textContent = m.title || "Yeni Parça";
    el("songIslandArtist").textContent = m.artist || m.album || "Müzik Çalar";
    el("songChangeIslandCard").classList.remove("hidden");
    trackTransitionBounds(420);

    clearTimeout(songPopupTimer);
    songPopupTimer = setTimeout(() => dismissSongChangeIsland(false), 3900);
  }

  function dismissSongChangeIsland(suppressExpand = false) {
    clearTimeout(songPopupTimer);
    state.songPopupOpen = false;
    el("songChangeIslandCard")?.classList.add("hidden");
    shell.classList.remove("song-popup-showing");
    send("setPopupCardState", { open: !!state.winNotifPopupOpen, suppressExpand });
    trackTransitionBounds(400);
  }

  el("songChangeIslandCard").addEventListener("mouseenter", () => {
    clearTimeout(songPopupTimer);
  });
  el("songChangeIslandCard").addEventListener("mouseleave", () => {
    if (state.songPopupOpen) {
      clearTimeout(songPopupTimer);
      songPopupTimer = setTimeout(() => dismissSongChangeIsland(false), 1600);
    }
  });
  el("songChangeIslandCard").addEventListener("click", (e) => {
    if (e.target.closest("button")) return;
    send("activateNotification", {
      appUserModelId: state.media.sourceAumid || "",
      appName: state.media.sourceApp || "",
      title: state.media.title || "",
      body: ""
    });
    dismissSongChangeIsland(true);
  });

  el("btnDismissSongIsland").addEventListener("click", (e) => {
    e.stopPropagation();
    dismissSongChangeIsland(true);
  });
  el("btnSongIslandNext").addEventListener("click", (e) => {
    e.stopPropagation();
    send("mediaNext");
  });

  const BG_SPEC_COUNT = 32;
  const bgSpecCurrent = new Float32Array(BG_SPEC_COUNT);
  const bgSpecTarget = new Float32Array(BG_SPEC_COUNT);
  let bgSpecRafId = 0;

  function parseAmbientRgbTuple() {
    const raw = getComputedStyle(document.documentElement).getPropertyValue("--ambient-rgb").trim();
    const parts = raw.split(",").map((x) => parseInt(x.trim(), 10));
    if (parts.length === 3 && parts.every((n) => Number.isFinite(n))) {
      return parts;
    }
    return [139, 92, 246];
  }

  function drawSpectrumOnCanvas(canvas) {
    if (!canvas) return;
    const ctx = canvas.getContext("2d");
    const w = canvas.width;
    const h = canvas.height;
    ctx.clearRect(0, 0, w, h);

    const [r, g, b] = parseAmbientRgbTuple();
    const gap = 4;
    const padX = 10;
    const usableW = w - padX * 2;
    const barW = Math.max(3, (usableW - gap * (BG_SPEC_COUNT - 1)) / BG_SPEC_COUNT);
    const maxBarH = h * 0.78;

    const grad = ctx.createLinearGradient(0, h - maxBarH, 0, h);
    grad.addColorStop(0, `rgba(${r}, ${g}, ${b}, 0.92)`);
    grad.addColorStop(0.55, `rgba(${r}, ${g}, ${b}, 0.45)`);
    grad.addColorStop(1, `rgba(${r}, ${g}, ${b}, 0.06)`);
    ctx.fillStyle = grad;

    // Subtle smooth wave glow path behind the bars
    ctx.beginPath();
    ctx.moveTo(padX, h);
    for (let i = 0; i < BG_SPEC_COUNT; i++) {
      const val = bgSpecCurrent[i];
      const bx = padX + i * (barW + gap) + barW * 0.5;
      const by = h - Math.max(2, val * maxBarH);
      ctx.lineTo(bx, by);
    }
    ctx.lineTo(w - padX, h);
    ctx.closePath();
    const waveGrad = ctx.createLinearGradient(0, h - maxBarH, 0, h);
    waveGrad.addColorStop(0, `rgba(${r}, ${g}, ${b}, 0.24)`);
    waveGrad.addColorStop(1, `rgba(${r}, ${g}, ${b}, 0.0)`);
    ctx.fillStyle = waveGrad;
    ctx.fill();

    // Rounded vertical spectrum bars
    ctx.fillStyle = grad;
    for (let i = 0; i < BG_SPEC_COUNT; i++) {
      const val = bgSpecCurrent[i];
      if (val <= 0.008) continue;
      const bh = Math.max(3, val * maxBarH);
      const bx = padX + i * (barW + gap);
      const by = h - bh;
      const rad = Math.min(barW * 0.5, bh * 0.5, 4.5);
      ctx.beginPath();
      ctx.roundRect(bx, by, barW, bh + 3, [rad, rad, 0, 0]);
      ctx.fill();
    }
  }

  function stepBgSpectrumLoop() {
    let anyAlive = false;
    for (let i = 0; i < BG_SPEC_COUNT; i++) {
      const tgt = bgSpecTarget[i];
      const cur = bgSpecCurrent[i];
      const next = tgt > cur
        ? cur + (tgt - cur) * 0.42
        : cur + (tgt - cur) * 0.16;
      bgSpecCurrent[i] = next < 0.004 ? 0 : next;
      if (bgSpecCurrent[i] > 0.004 || tgt > 0.004) anyAlive = true;
    }

    drawSpectrumOnCanvas(el("mediaBgSpectrum"));
    if (state.songPopupOpen) {
      drawSpectrumOnCanvas(el("songPopupBgSpectrum"));
    }

    if (anyAlive && state.settings.enableRealSpectrum !== false) {
      bgSpecRafId = requestAnimationFrame(stepBgSpectrumLoop);
    } else {
      bgSpecRafId = 0;
      const c1 = el("mediaBgSpectrum");
      c1?.getContext("2d")?.clearRect(0, 0, c1.width, c1.height);
      const c2 = el("songPopupBgSpectrum");
      c2?.getContext("2d")?.clearRect(0, 0, c2.width, c2.height);
    }
  }

  function applyLiveSpectrum({ left = 0, right = 0, peak = 0, bands = null }) {
    const eqIds = ["compactEq", "expandedEq", "songIslandEq"];
    if (state.settings.enableRealSpectrum === false || peak <= 0.005) {
      eqIds.forEach((id) => {
        const box = el(id);
        if (!box) return;
        box.classList.remove("live-spectrum");
        box.querySelectorAll("span").forEach((sp) => { sp.style.height = ""; });
      });
      bgSpecTarget.fill(0);
      if (!bgSpecRafId) bgSpecRafId = requestAnimationFrame(stepBgSpectrumLoop);
      document.documentElement.style.setProperty("--bass-glow-px", "0px");
      document.documentElement.style.setProperty("--bass-glow-alpha", "0.34");
      return;
    }

    // Populate 32 background spectrum bar targets from real 28-band WASAPI FFT
    if (Array.isArray(bands) && bands.length > 0) {
      for (let i = 0; i < BG_SPEC_COUNT; i++) {
        const pos = (i / (BG_SPEC_COUNT - 1)) * (bands.length - 1);
        const i0 = Math.floor(pos);
        const i1 = Math.min(bands.length - 1, i0 + 1);
        const frac = pos - i0;
        const raw = bands[i0] * (1 - frac) + bands[i1] * frac;
        bgSpecTarget[i] = Math.min(1, Math.max(0.03, raw));
      }
    } else {
      const t = performance.now() * 0.012;
      for (let i = 0; i < BG_SPEC_COUNT; i++) {
        const ch = i < BG_SPEC_COUNT / 2 ? left : right;
        bgSpecTarget[i] = Math.min(1, Math.pow(ch * 1.6, 0.75) * (0.5 + 0.5 * Math.sin(t + i * 0.45)));
      }
    }
    if (!bgSpecRafId) {
      bgSpecRafId = requestAnimationFrame(stepBgSpectrumLoop);
    }

    // Boost dynamic curve for mini eq badges
    const l = Math.min(1, Math.pow(left * 1.65, 0.72));
    const r = Math.min(1, Math.pow(right * 1.65, 0.72));
    const p = Math.min(1, Math.pow(peak * 1.7, 0.75));
    const miniBands = Array.isArray(bands) && bands.length >= 16
      ? [
          Math.max(0.18, bands[1]),
          Math.max(0.2, bands[4]),
          Math.max(0.18, bands[9]),
          Math.max(0.2, bands[15]),
          Math.max(0.16, bands[22] || bands[15])
        ]
      : [l, p, (l + r) * 0.5, r, r * 0.8];

    eqIds.forEach((id) => {
      const box = el(id);
      if (!box) return;
      box.classList.add("live-spectrum");
      box.querySelectorAll("span").forEach((sp, idx) => {
        sp.style.height = `${Math.round(Math.min(1, miniBands[idx % miniBands.length]) * 100)}%`;
      });
    });

    const bassHit = Array.isArray(bands) && bands.length >= 3
      ? Math.max(p, (bands[0] + bands[1] + bands[2]) / 3)
      : p;
    const glowPx = Math.round(bassHit * 24);
    const glowAlpha = (0.28 + bassHit * 0.46).toFixed(2);
    document.documentElement.style.setProperty("--bass-glow-px", `${glowPx}px`);
    document.documentElement.style.setProperty("--bass-glow-alpha", glowAlpha);
  }

  // --- 1) WINDOWS NOTIFICATIONS IN NOTCH + NOTIFICATION CENTER ---
  let winNotifTimer = null;
  function showWinNotifIsland(notif) {
    if (state.settings.enableWinNotifications === false) return;
    el("notifUnreadDot").classList.remove("hidden");

    if (state.expanded || state.alarmModalOpen) {
      showToast(`🔔 ${notif.appName}: ${notif.title}`);
      return;
    }

    if (state.songPopupOpen) dismissSongChangeIsland(false);
    if (state.btPopupOpen) dismissBtIsland(false);
    state.winNotifPopupOpen = true;
    state.currentPopupNotif = notif;
    send("setPopupCardState", { open: true, suppressExpand: false });
    shell.classList.add("win-notif-showing");

    const logoBox = el("wnIslandLogo");
    if (notif.iconBase64) {
      logoBox.innerHTML = `<img src="${notif.iconBase64}" alt="" />`;
    } else {
      logoBox.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg>`;
    }

    el("wnIslandApp").textContent = notif.appName || "BİLDİRİM";
    el("wnIslandTime").textContent = notif.timeText || "";
    el("wnIslandTitle").textContent = notif.title || "";
    el("wnIslandBody").textContent = notif.body || "";
    el("wnIslandBody").classList.toggle("hidden", !notif.body);

    const card = el("winNotifIslandCard");
    card.title = `${notif.appName || "Uygulamayı"} açmak için tıklayın`;
    card.classList.remove("hidden");
    trackTransitionBounds(420);

    clearTimeout(winNotifTimer);
    winNotifTimer = setTimeout(() => dismissWinNotifIsland(false), 4500);
  }

  function dismissWinNotifIsland(suppressExpand = false) {
    clearTimeout(winNotifTimer);
    state.winNotifPopupOpen = false;
    el("winNotifIslandCard").classList.add("hidden");
    shell.classList.remove("win-notif-showing");
    send("setPopupCardState", { open: !!state.songPopupOpen, suppressExpand });
    trackTransitionBounds(400);
  }

  el("winNotifIslandCard").addEventListener("mouseenter", () => {
    clearTimeout(winNotifTimer);
  });
  el("winNotifIslandCard").addEventListener("mouseleave", () => {
    if (state.winNotifPopupOpen) {
      clearTimeout(winNotifTimer);
      winNotifTimer = setTimeout(() => dismissWinNotifIsland(false), 1800);
    }
  });
  el("winNotifIslandCard").addEventListener("click", (e) => {
    if (e.target.closest("#btnDismissWnIsland")) return;
    if (state.currentPopupNotif) {
      send("activateNotification", state.currentPopupNotif);
    }
    dismissWinNotifIsland(true);
  });

  el("btnDismissWnIsland").addEventListener("click", (e) => {
    e.stopPropagation();
    dismissWinNotifIsland(true);
  });

  function renderWinNotifHistory(items) {
    state.winNotifHistory = items || [];
    const box = el("winNotifHistoryList");
    box.innerHTML = "";
    if (state.winNotifHistory.length === 0) {
      box.innerHTML = `<div class="empty-hint">Henüz yakalanan Windows bildirimi yok.<br/>Üstteki "Test Bildirimi" butonuyla çentik bildirimini deneyebilirsiniz.</div>`;
      return;
    }

    state.winNotifHistory.forEach((n) => {
      const row = document.createElement("div");
      row.className = "cal-ev-row clickable-tile";
      row.title = `${n.appName || "Uygulamayı"} açmak için tıklayın`;
      row.addEventListener("click", () => {
        closeNotchModal("notifCenterPopover");
        send("activateNotification", n);
      });

      if (n.iconBase64) {
        const img = document.createElement("img");
        img.className = "sr-icon";
        img.style.borderRadius = "6px";
        img.src = n.iconBase64;
        row.appendChild(img);
      }

      const body = document.createElement("div");
      body.className = "cal-ev-body";
      body.innerHTML = `<div class="cal-ev-title"></div><div class="cal-ev-note"></div>`;
      body.querySelector(".cal-ev-title").textContent = `${n.appName} • ${n.title}`;
      body.querySelector(".cal-ev-note").textContent = n.body || "";

      const tm = document.createElement("span");
      tm.className = "index-badge";
      tm.textContent = n.timeText || "";

      row.append(body, tm);
      box.appendChild(row);
    });
  }

  el("btnNotifCenter").addEventListener("click", () => {
    toggleNotchModal("notifCenterPopover", () => {
      el("notifUnreadDot").classList.add("hidden");
      send("getWinNotifications");
    });
  });
  el("btnCloseNotifCenter").addEventListener("click", () => {
    closeNotchModal("notifCenterPopover");
  });
  el("btnClearWinNotifs").addEventListener("click", () => send("clearWinNotifications"));
  el("btnWinDndSettings").addEventListener("click", () => send("openWinDndSettings"));
  el("btnTestWinNotif").addEventListener("click", () => {
    closeNotchModal("notifCenterPopover", true);
    send("collapse");
    setTimeout(() => send("testNotchNotification"), 360);
  });

  // --- 2) LIVE SYNCED KARAOKE LYRICS (LRCLIB FREE API) ---
  function parseLrcText(lrc) {
    const lines = [];
    const regex = /\[(\d{1,2}):(\d{2})(?:\.(\d{1,3}))?\](.*)/g;
    let match;
    while ((match = regex.exec(lrc)) !== null) {
      const mins = parseInt(match[1], 10);
      const secs = parseInt(match[2], 10);
      const msStr = (match[3] || "0").padEnd(3, "0");
      const timeSec = mins * 60 + secs + parseInt(msStr, 10) / 1000;
      const text = match[4].trim();
      if (text) lines.push({ timeSec, text });
    }
    return lines.sort((a, b) => a.timeSec - b.timeSec);
  }

  async function fetchLyricsIfNeeded(title, artist) {
    if (state.settings.enableLiveLyrics === false || !title) {
      el("liveLyricLine").classList.add("hidden");
      el("btnToggleLyricsSheet").classList.add("hidden");
      return;
    }

    const cleanTitle = title.replace(/\s*\([^)]*official[^)]*\)|\s*\[[^\]]*video[^\]]*\]/gi, "").trim();
    const key = `${cleanTitle}|${artist || ""}`;
    if (key === state.lyricsTrackKey) return;
    state.lyricsTrackKey = key;
    state.lyricsLines = [];
    state.currentLyricText = "";
    el("liveLyricLine").classList.add("hidden");
    el("btnToggleLyricsSheet").classList.add("hidden");

    try {
      const q = artist ? `${cleanTitle} ${artist}` : cleanTitle;
      const res = await fetch(`https://lrclib.net/api/search?q=${encodeURIComponent(q)}`);
      if (!res.ok) return;
      const arr = await res.json();
      if (!Array.isArray(arr) || arr.length === 0) return;

      const syncedHit = arr.find((x) => x.syncedLyrics) || arr[0];
      if (syncedHit?.syncedLyrics) {
        state.lyricsLines = parseLrcText(syncedHit.syncedLyrics);
      } else if (syncedHit?.plainLyrics) {
        state.lyricsLines = syncedHit.plainLyrics
          .split("\n")
          .map((t, i) => ({ timeSec: i * 4, text: t.trim(), plain: true }))
          .filter((x) => x.text);
      }

      if (state.lyricsLines.length > 0 && state.lyricsTrackKey === key) {
        el("btnToggleLyricsSheet").classList.remove("hidden");
        renderFullLyricsSheet();
        syncActiveLyricLine();
      }
    } catch {}
  }

  function renderFullLyricsSheet() {
    const box = el("lyricsFullList");
    box.innerHTML = "";
    state.lyricsLines.forEach((ln, idx) => {
      const row = document.createElement("div");
      row.className = "lyric-row";
      row.dataset.idx = String(idx);
      row.textContent = ln.text;
      row.addEventListener("click", () => {
        if (!ln.plain && state.media.durationSec > 0) {
          send("mediaSeek", { seconds: ln.timeSec });
        }
      });
      box.appendChild(row);
    });
  }

  function syncActiveLyricLine() {
    if (state.settings.enableLiveLyrics === false || state.lyricsLines.length === 0) return;
    const pos = state.media.positionSec || 0;
    let activeIdx = 0;
    for (let i = 0; i < state.lyricsLines.length; i++) {
      if (state.lyricsLines[i].timeSec <= pos + 0.35) activeIdx = i;
      else break;
    }

    const lineObj = state.lyricsLines[activeIdx];
    if (!lineObj) return;

    if (state.currentLyricText !== lineObj.text) {
      state.currentLyricText = lineObj.text;
      const bar = el("liveLyricLine");
      bar.textContent = `♪ ${lineObj.text}`;
      bar.classList.remove("hidden");

      const sheetRows = el("lyricsFullList").querySelectorAll(".lyric-row");
      sheetRows.forEach((r, idx) => {
        const isAct = idx === activeIdx;
        r.classList.toggle("active", isAct);
        if (isAct && !el("lyricsSheetPopover").classList.contains("hidden")) {
          r.scrollIntoView({ block: "center", behavior: "smooth" });
        }
      });
    }
  }

  el("liveLyricLine").addEventListener("click", () => openNotchModal("lyricsSheetPopover"));
  el("btnToggleLyricsSheet").addEventListener("click", () => toggleNotchModal("lyricsSheetPopover"));
  el("btnCloseLyricsSheet").addEventListener("click", () => closeNotchModal("lyricsSheetPopover"));

  // --- 3) PROCESS HUNTER (HEAVY CPU/RAM APPS) ---
  el("tileCpuHunter").addEventListener("click", () => {
    if (state.settings.enableProcessHunter === false) return;
    openNotchModal("processHunterPopover");
    send("getHeavyProcesses");
  });
  el("btnRefreshHeavy").addEventListener("click", () => send("getHeavyProcesses"));
  el("btnCloseHeavy").addEventListener("click", () => closeNotchModal("processHunterPopover"));

  function renderHeavyProcesses(procs) {
    const box = el("heavyProcessList");
    box.innerHTML = "";
    if (!procs || procs.length === 0) {
      box.innerHTML = `<div class="empty-hint">Yüksek kaynak kullanan uygulama bulunamadı.</div>`;
      return;
    }
    procs.forEach((p) => {
      const row = document.createElement("div");
      row.className = "mixer-row";
      if (p.iconBase64) {
        const img = document.createElement("img");
        img.className = "sr-icon";
        img.src = p.iconBase64;
        row.appendChild(img);
      }
      const nm = document.createElement("div");
      nm.className = "sr-text";
      nm.innerHTML = `<div class="sr-name"></div><div class="sr-sub"></div>`;
      nm.querySelector(".sr-name").textContent = p.name;
      nm.querySelector(".sr-sub").textContent = `RAM: ${p.ramMb} MB • CPU: %${p.cpuPercent}`;

      const killBtn = document.createElement("button");
      killBtn.className = "tiny-btn";
      killBtn.style.color = "#fda4af";
      killBtn.textContent = "Sonlandır";
      killBtn.addEventListener("click", () => send("killHeavyProcess", { pid: p.processId }));

      row.append(nm, killBtn);
      box.appendChild(row);
    });
  }

  // --- 4) ONE-CLICK WORKSPACE / GAMING / CINEMA PROFILES ---
  document.querySelectorAll("[data-profile]").forEach((btn) => {
    btn.addEventListener("click", () => {
      const prof = btn.dataset.profile;
      state.activeProfile = prof;
      document.querySelectorAll("[data-profile]").forEach((b) => b.classList.toggle("active", b === btn));

      if (prof === "game") {
        send("optimizeRam");
        if (!state.stats.caffeineActive) send("quickAction", { action: "caffeine" });
        state.settings.autoHideFullscreen = true;
        state.settings.suppressWinPopups = true;
        applySettingsToUi(state.settings);
        pushSettings();
        showToast("🎮 Oyun Modu: RAM temizlendi, uyku ve sağ alt balonlar kapatıldı");
      } else if (prof === "work") {
        state.pomoTotalSec = 25 * 60;
        state.pomoRemainSec = 25 * 60;
        state.pomoLabel = "İş / Odak";
        state.pomoRunning = true;
        renderPomodoro();
        state.settings.suppressWinPopups = true;
        applySettingsToUi(state.settings);
        pushSettings();
        showToast("💼 İş / Odak Modu: 25 dk sayaç başlatıldı, bildirimler çentiğe alındı");
      } else if (prof === "cinema") {
        if (!state.stats.caffeineActive) send("quickAction", { action: "caffeine" });
        state.settings.autoHideFullscreen = true;
        applySettingsToUi(state.settings);
        pushSettings();
        showToast("🎬 Sinema Modu: Ekran uyanık, tam ekranda otomatik gizleme aktif");
      } else {
        state.pomoRunning = false;
        renderPomodoro();
        if (state.stats.caffeineActive) send("quickAction", { action: "caffeine" });
        showToast("Normal masaüstü moduna dönüldü");
      }
    });
  });

  // --- 5) FAST IMAGE CONVERTER (WEBP / PNG / JPG) ---
  el("btnPickConvImg").addEventListener("click", () => send("pickConvertImage"));
  el("btnRevealConverted").addEventListener("click", () => {
    if (state.lastConvertedOutPath) {
      send("revealInExplorer", { path: state.lastConvertedOutPath });
    }
  });

  el("btnRunConvert").addEventListener("click", () => {
    if (!state.convSource?.dataUrl) {
      showToast("Lütfen önce bir görsel seçin");
      return;
    }
    const fmt = el("convTargetFmt").value;
    const scale = Number(el("convScaleSel").value) || 1;
    const mime = fmt === "jpg" ? "image/jpeg" : fmt === "webp" ? "image/webp" : "image/png";

    const img = new Image();
    img.onload = () => {
      const w = Math.max(1, Math.round(img.naturalWidth * scale));
      const h = Math.max(1, Math.round(img.naturalHeight * scale));
      const cnv = document.createElement("canvas");
      cnv.width = w;
      cnv.height = h;
      const ctx = cnv.getContext("2d");
      if (fmt === "jpg") {
        ctx.fillStyle = "#ffffff";
        ctx.fillRect(0, 0, w, h);
      }
      ctx.drawImage(img, 0, 0, w, h);
      const outDataUrl = cnv.toDataURL(mime, 0.9);
      send("saveConvertedImage", {
        sourcePath: state.convSource.sourcePath,
        targetExt: fmt,
        base64Data: outDataUrl
      });
    };
    img.src = state.convSource.dataUrl;
  });

  // --- INTERACTIVE CALENDAR, DAY NOTES & ALARMS ---
  function toDateIso(y, mZeroBased, d) {
    return `${y}-${String(mZeroBased + 1).padStart(2, "0")}-${String(d).padStart(2, "0")}`;
  }

  function getTodayIso() {
    const n = new Date();
    return toDateIso(n.getFullYear(), n.getMonth(), n.getDate());
  }

  function parseIsoDate(iso) {
    const [y, m, d] = (iso || getTodayIso()).split("-").map(Number);
    return new Date(y, (m || 1) - 1, d || 1);
  }

  function formatFullTurkishIso(iso) {
    const dt = parseIsoDate(iso);
    return `${dt.getDate()} ${TR_MONTHS[dt.getMonth()]} ${dt.getFullYear()}`;
  }

  function updateOverviewTodayCalBadge() {
    const todayIso = getTodayIso();
    const todayList = state.calendarEvents.filter((e) => e.dateIso === todayIso);
    const badge = el("todayCalBadge");
    if (!badge) return;
    if (todayList.length === 0) {
      badge.classList.add("hidden");
      return;
    }

    const nextAlarm = todayList
      .filter((e) => e.hasAlarm && !e.triggered)
      .sort((a, b) => (a.timeHHmm || "99:99").localeCompare(b.timeHHmm || "99:99"))[0];

    if (nextAlarm) {
      badge.classList.add("has-alarm");
      badge.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"/><path d="M13.73 21a2 2 0 0 1-3.46 0"/></svg><span>${nextAlarm.timeHHmm}</span>`;
      badge.title = `Bugün ${nextAlarm.timeHHmm}: ${nextAlarm.title}`;
    } else {
      badge.classList.remove("has-alarm");
      badge.innerHTML = `<svg class="v-ico" viewBox="0 0 24 24"><rect x="3" y="4" width="18" height="18" rx="2"/><line x1="3" y1="10" x2="21" y2="10"/></svg><span>${todayList.length}</span>`;
      badge.title = `Bugün ${todayList.length} takvim notu var`;
    }
    badge.classList.remove("hidden");
  }

  function renderCalendar() {
    if (!state.calSelectedIso) state.calSelectedIso = getTodayIso();
    const todayIso = getTodayIso();
    const y = state.calViewYear;
    const m = state.calViewMonth;

    el("calMonthTitle").textContent = `${TR_MONTHS[m]} ${y}`;

    const firstDay = new Date(y, m, 1);
    // Convert Sunday=0..Saturday=6 to Monday=0..Sunday=6
    const startOffset = (firstDay.getDay() + 6) % 7;
    const daysInMonth = new Date(y, m + 1, 0).getDate();
    const prevMonthDays = new Date(y, m, 0).getDate();

    const grid = el("calDaysGrid");
    grid.innerHTML = "";

    const totalCells = 42;
    for (let i = 0; i < totalCells; i++) {
      let cellY = y, cellM = m, cellD = 1;
      let otherMonth = false;

      if (i < startOffset) {
        otherMonth = true;
        cellD = prevMonthDays - startOffset + i + 1;
        const pm = new Date(y, m - 1, 1);
        cellY = pm.getFullYear();
        cellM = pm.getMonth();
      } else if (i >= startOffset + daysInMonth) {
        otherMonth = true;
        cellD = i - (startOffset + daysInMonth) + 1;
        const nm = new Date(y, m + 1, 1);
        cellY = nm.getFullYear();
        cellM = nm.getMonth();
      } else {
        cellD = i - startOffset + 1;
      }

      const iso = toDateIso(cellY, cellM, cellD);
      const dayEvents = state.calendarEvents.filter((ev) => ev.dateIso === iso);
      const hasNote = dayEvents.length > 0;
      const hasAlarm = dayEvents.some((ev) => ev.hasAlarm && !ev.triggered);

      const btn = document.createElement("button");
      btn.className = "cal-day-cell"
        + (otherMonth ? " other-month" : "")
        + (iso === todayIso ? " today" : "")
        + (iso === state.calSelectedIso ? " selected" : "");

      let dotsHtml = "";
      if (hasNote || hasAlarm) {
        dotsHtml = `<div class="cal-dots">${hasNote ? '<span class="cal-dot-note"></span>' : ""}${hasAlarm ? '<span class="cal-dot-alarm"></span>' : ""}</div>`;
      }
      btn.innerHTML = `<span>${cellD}</span>${dotsHtml}`;

      btn.addEventListener("click", () => {
        state.calSelectedIso = iso;
        if (otherMonth) {
          state.calViewYear = cellY;
          state.calViewMonth = cellM;
        }
        renderCalendar();
      });

      grid.appendChild(btn);
    }

    renderSelectedDayAgenda();
    updateOverviewTodayCalBadge();
  }

  function renderSelectedDayAgenda() {
    const selIso = state.calSelectedIso || getTodayIso();
    const selDate = parseIsoDate(selIso);
    const todayDate = parseIsoDate(getTodayIso());
    const diffDays = Math.round((selDate - todayDate) / (1000 * 60 * 60 * 24));

    let relText = selDate.toLocaleDateString("tr-TR", { weekday: "long" });
    if (diffDays === 0) relText += " • Bugün";
    else if (diffDays === 1) relText += " • Yarın";
    else if (diffDays === -1) relText += " • Dün";
    else if (diffDays > 1) relText += ` • ${diffDays} gün sonra`;

    el("calSelectedTitle").textContent = formatFullTurkishIso(selIso);
    el("calSelectedSub").textContent = relText;

    const dayEvents = state.calendarEvents
      .filter((ev) => ev.dateIso === selIso)
      .sort((a, b) => (a.timeHHmm || "99:99").localeCompare(b.timeHHmm || "99:99"));

    el("calDayCountBadge").textContent = `${dayEvents.length} kayıt`;

    const box = el("calEventsList");
    box.innerHTML = "";

    if (dayEvents.length === 0) {
      // Show upcoming future events across calendar if selected day is empty
      const upcoming = state.calendarEvents
        .filter((ev) => ev.dateIso >= getTodayIso() && !ev.triggered)
        .sort((a, b) => `${a.dateIso} ${a.timeHHmm}`.localeCompare(`${b.dateIso} ${b.timeHHmm}`))
        .slice(0, 4);

      if (upcoming.length === 0) {
        box.innerHTML = `<div class="empty-hint">Bu güne ait not veya alarm yok.<br/>Üstteki kutudan not yazıp saatli alarm kurabilirsiniz.</div>`;
        return;
      }

      const hdr = document.createElement("div");
      hdr.className = "metric-sub";
      hdr.style.padding = "2px 4px";
      hdr.textContent = "BU GÜN BOŞ • YAKLAŞAN PLANLAR:";
      box.appendChild(hdr);

      upcoming.forEach((ev) => box.appendChild(buildCalEventRow(ev, true)));
      return;
    }

    dayEvents.forEach((ev) => box.appendChild(buildCalEventRow(ev, false)));
  }

  function buildCalEventRow(ev, showDatePrefix) {
    const row = document.createElement("div");
    row.className = "cal-ev-row";

    const badge = document.createElement("span");
    badge.className = "cal-ev-time" + (!ev.hasAlarm ? " note-only" : "");
    const prefix = showDatePrefix ? `${ev.dateIso.slice(8, 10)}.${ev.dateIso.slice(5, 7)} ` : "";
    badge.textContent = ev.hasAlarm
      ? `${prefix}${ev.triggered ? "✓" : "🔔"} ${ev.timeHHmm}`
      : `${prefix}Not`;

    const body = document.createElement("div");
    body.className = "cal-ev-body";
    const t = document.createElement("div");
    t.className = "cal-ev-title";
    t.textContent = ev.title;
    body.appendChild(t);

    if (ev.note) {
      const n = document.createElement("div");
      n.className = "cal-ev-note";
      n.textContent = ev.note;
      body.appendChild(n);
    }

    const del = document.createElement("button");
    del.className = "tiny-btn ico-only";
    del.innerHTML = SVG_ICONS.close;
    del.title = "Sil";
    del.addEventListener("click", () => {
      state.calendarEvents = state.calendarEvents.filter((x) => x.id !== ev.id);
      send("saveCalendarEvents", { events: state.calendarEvents });
      renderCalendar();
    });

    row.append(badge, body, del);
    return row;
  }

  function jumpCalendarToToday() {
    const now = new Date();
    state.calViewYear = now.getFullYear();
    state.calViewMonth = now.getMonth();
    state.calSelectedIso = getTodayIso();
    renderCalendar();
  }

  el("btnCalPrev").addEventListener("click", () => {
    const d = new Date(state.calViewYear, state.calViewMonth - 1, 1);
    state.calViewYear = d.getFullYear();
    state.calViewMonth = d.getMonth();
    renderCalendar();
  });

  el("btnCalNext").addEventListener("click", () => {
    const d = new Date(state.calViewYear, state.calViewMonth + 1, 1);
    state.calViewYear = d.getFullYear();
    state.calViewMonth = d.getMonth();
    renderCalendar();
  });

  el("btnCalToday").addEventListener("click", jumpCalendarToToday);

  el("calTitleInput").addEventListener("focus", () => send("focusWindow"));
  el("calNoteInput").addEventListener("focus", () => send("focusWindow"));
  el("calAlarmCheck").addEventListener("change", (e) => {
    el("calTimeInput").disabled = !e.target.checked;
    el("calTimeInput").style.opacity = e.target.checked ? "1" : "0.4";
  });

  function saveNewCalendarEvent() {
    const titleInp = el("calTitleInput");
    const noteInp = el("calNoteInput");
    const title = titleInp.value.trim();
    const note = noteInp.value.trim();
    if (!title && !note) {
      showToast("Lütfen bir not veya başlık yazın");
      return;
    }

    const hasAlarm = el("calAlarmCheck").checked;
    const timeVal = el("calTimeInput").value || "09:00";
    const iso = state.calSelectedIso || getTodayIso();

    state.calendarEvents.push({
      id: crypto.randomUUID(),
      dateIso: iso,
      title: title || note,
      note: title ? note : "",
      hasAlarm,
      timeHHmm: timeVal,
      triggered: false
    });

    titleInp.value = "";
    noteInp.value = "";
    send("saveCalendarEvents", { events: state.calendarEvents });
    renderCalendar();
    showToast(hasAlarm ? `${formatFullTurkishIso(iso)} • ${timeVal} alarmı kuruldu` : "Takvim notu kaydedildi");
  }

  el("btnSaveCalEvent").addEventListener("click", saveNewCalendarEvent);
  el("calTitleInput").addEventListener("keydown", (e) => {
    if (e.key === "Enter") {
      e.preventDefault();
      saveNewCalendarEvent();
    }
  });

  // Sculpted Dynamic Island Alarm Capsule Controls & Harmonic Melody
  function playAlarmMelody() {
    try {
      const ctx = new AudioContext();
      const notes = [
        { f: 587.33, t: 0.0, d: 0.36 },  // D5
        { f: 739.99, t: 0.14, d: 0.38 }, // F#5
        { f: 880.00, t: 0.28, d: 0.42 }, // A5
        { f: 1174.66, t: 0.44, d: 0.65 } // D6
      ];
      notes.forEach(({ f, t, d }) => {
        const osc = ctx.createOscillator();
        const sub = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.type = "sine";
        sub.type = "triangle";
        osc.frequency.value = f;
        sub.frequency.value = f * 0.5;

        gain.gain.setValueAtTime(0.001, ctx.currentTime + t);
        gain.gain.linearRampToValueAtTime(0.15, ctx.currentTime + t + 0.025);
        gain.gain.exponentialRampToValueAtTime(0.0008, ctx.currentTime + t + d);

        osc.connect(gain);
        sub.connect(gain);
        gain.connect(ctx.destination);
        osc.start(ctx.currentTime + t);
        sub.start(ctx.currentTime + t);
        osc.stop(ctx.currentTime + t + d + 0.02);
        sub.stop(ctx.currentTime + t + d + 0.02);
      });
    } catch {}
  }

  let alarmRepeatTimer = null;
  let activeAlarmDateIso = "";
  function showCalendarAlarmModal(ev) {
    state.activeAlarmEventId = ev.id || null;
    activeAlarmDateIso = ev.dateIso || getTodayIso();
    state.alarmHasNote = !!(ev.note && ev.note.trim());
    state.alarmModalOpen = true;
    state.expanded = true;

    send("syncGeminiWeb", { visible: false, x: 0, y: 0, width: 0, height: 0 });

    el("alarmModalDateTime").textContent = `${formatFullTurkishIso(activeAlarmDateIso)} • ${ev.timeHHmm || "09:00"}`;
    el("alarmModalTitle").textContent = ev.title || "Takvim Hatırlatıcısı";
    el("alarmModalNote").textContent = ev.note || "";
    el("alarmModalNote").classList.toggle("hidden", !state.alarmHasNote);
    el("calendarAlarmModal").classList.remove("hidden");

    syncExpandedHeight();

    playAlarmMelody();
    clearInterval(alarmRepeatTimer);
    let rings = 0;
    alarmRepeatTimer = setInterval(() => {
      rings++;
      if (rings >= 4 || !state.alarmModalOpen) {
        clearInterval(alarmRepeatTimer);
        return;
      }
      playAlarmMelody();
    }, 3300);
  }

  function closeCalendarAlarmModal(openCalendarAfter = false) {
    clearInterval(alarmRepeatTimer);
    state.alarmModalOpen = false;
    el("calendarAlarmModal").classList.add("hidden");
    shell.classList.remove("alarm-ringing");
    if (openCalendarAfter) {
      state.expanded = true;
      state.calSelectedIso = activeAlarmDateIso || getTodayIso();
      renderCalendar();
      switchTab("calendar");
    } else {
      syncExpandedHeight();
    }
  }

  el("btnDismissCalAlarm").addEventListener("click", () => {
    closeCalendarAlarmModal(false);
    send("dismissCalendarAlarm");
  });

  el("btnOpenAlarmInCal").addEventListener("click", () => {
    closeCalendarAlarmModal(true);
    send("dismissCalendarAlarm");
  });

  el("btnSnooze5CalAlarm").addEventListener("click", () => {
    const id = state.activeAlarmEventId;
    closeCalendarAlarmModal(false);
    if (id) send("snoozeCalendarAlarm", { id, minutes: 5 });
    else send("dismissCalendarAlarm");
  });

  el("btnSnoozeCalAlarm").addEventListener("click", () => {
    const id = state.activeAlarmEventId;
    closeCalendarAlarmModal(false);
    if (id) send("snoozeCalendarAlarm", { id, minutes: 10 });
    else send("dismissCalendarAlarm");
  });

  el("btnPreviewCalAlarm").addEventListener("click", () => {
    const sampleTitle = el("calTitleInput").value.trim() || "Örnek Takvim Alarmı";
    const sampleNote = el("calNoteInput").value.trim() || "Günü ve saati geldiğinde çentik bu şekilde animasyonlu olarak uyarır.";
    const sampleTime = el("calTimeInput").value || "18:00";
    showCalendarAlarmModal({
      id: null,
      dateIso: state.calSelectedIso || getTodayIso(),
      title: sampleTitle,
      note: sampleNote,
      timeHHmm: sampleTime
    });
  });

  document.querySelectorAll(".qa-chip").forEach((btn) => {
    btn.addEventListener("click", () => send("quickAction", { action: btn.dataset.qa }));
  });

  // --- TAB 3: INSTANT SEARCH & LIVE MATH CALCULATOR ---
  function tryEvalMath(expr) {
    const cleaned = expr.replace(/,/g, ".").trim();
    if (!/^[0-9+\-*/().%\s^]+$/.test(cleaned)) return null;
    if (!/[+\-*/%^]/.test(cleaned) || !/\d/.test(cleaned)) return null;
    try {
      const jsExpr = cleaned.replace(/\^/g, "**");
      const val = Function(`"use strict"; return (${jsExpr});`)();
      if (typeof val === "number" && Number.isFinite(val)) {
        return Number.isInteger(val) ? String(val) : Number(val.toFixed(6)).toString();
      }
    } catch {}
    return null;
  }

  function renderSearchResults(results) {
    state.searchResults = results || [];
    state.selectedSearchIdx = 0;
    const list = el("searchResultsList");
    list.innerHTML = "";

    if (state.searchResults.length === 0) {
      list.innerHTML = `<div class="empty-hint">Eşleşen yerel dosya veya uygulama bulunamadı.<br/>Aşağıdan Web'de arayabilirsiniz.</div>`;
      return;
    }

    state.searchResults.forEach((item, idx) => {
      const row = document.createElement("div");
      row.className = "search-row" + (idx === state.selectedSearchIdx ? " selected" : "");

      if (item.iconBase64) {
        const img = document.createElement("img");
        img.className = "sr-icon";
        img.src = item.iconBase64;
        row.appendChild(img);
      } else {
        const fb = document.createElement("div");
        fb.className = "sr-fallback";
        fb.textContent = item.kind === "folder" ? "📁" : item.kind === "system" ? "⚙️" : "🚀";
        row.appendChild(fb);
      }

      const txt = document.createElement("div");
      txt.className = "sr-text";
      txt.innerHTML = `<div class="sr-name"></div><div class="sr-sub"></div>`;
      txt.querySelector(".sr-name").textContent = item.name;
      txt.querySelector(".sr-sub").textContent = item.subtitle;
      row.appendChild(txt);

      const acts = document.createElement("div");
      acts.className = "sr-actions";

      if (!item.path.startsWith("ms-")) {
        const btnDir = document.createElement("button");
        btnDir.className = "tiny-btn";
        btnDir.textContent = "Konum";
        btnDir.title = "Dosya Gezgininde Göster";
        btnDir.addEventListener("click", (ev) => {
          ev.stopPropagation();
          send("revealInExplorer", { path: item.path });
        });
        acts.appendChild(btnDir);

        const btnPin = document.createElement("button");
        btnPin.className = "tiny-btn";
        btnPin.textContent = "+Dock";
        btnPin.title = "Uygulamalar Sekmesine Ekle";
        btnPin.addEventListener("click", (ev) => {
          ev.stopPropagation();
          send("addSearchToDock", { path: item.path, name: item.name });
          showToast(`${item.name} Dock'a eklendi`);
        });
        acts.appendChild(btnPin);
      }

      row.appendChild(acts);
      row.addEventListener("click", () => {
        send("launchPath", { path: item.path, args: item.arguments || "" });
      });

      list.appendChild(row);
    });
  }

  function highlightSearchSelection() {
    const rows = el("searchResultsList").querySelectorAll(".search-row");
    rows.forEach((r, idx) => r.classList.toggle("selected", idx === state.selectedSearchIdx));
    rows[state.selectedSearchIdx]?.scrollIntoView({ block: "nearest" });
  }

  let currentCalcAnswer = null;
  el("searchInput").addEventListener("focus", () => send("focusWindow"));
  el("searchInput").addEventListener("input", (e) => {
    const q = e.target.value;
    currentCalcAnswer = tryEvalMath(q);
    if (currentCalcAnswer !== null) {
      el("calcValue").textContent = `= ${currentCalcAnswer}`;
      el("calcResultCard").classList.remove("hidden");
    } else {
      el("calcResultCard").classList.add("hidden");
    }

    el("webSearchRow").classList.toggle("hidden", q.trim().length === 0);
    send("search", { query: q });
  });

  el("calcResultCard").addEventListener("click", () => {
    if (currentCalcAnswer !== null) {
      send("copyText", { text: currentCalcAnswer });
      showToast(`${currentCalcAnswer} panoya kopyalandı`);
    }
  });

  el("searchInput").addEventListener("keydown", (e) => {
    if (e.key === "ArrowDown") {
      e.preventDefault();
      if (state.searchResults.length > 0) {
        state.selectedSearchIdx = (state.selectedSearchIdx + 1) % state.searchResults.length;
        highlightSearchSelection();
      }
    } else if (e.key === "ArrowUp") {
      e.preventDefault();
      if (state.searchResults.length > 0) {
        state.selectedSearchIdx = (state.selectedSearchIdx - 1 + state.searchResults.length) % state.searchResults.length;
        highlightSearchSelection();
      }
    } else if (e.key === "Enter") {
      e.preventDefault();
      if (currentCalcAnswer !== null && state.searchResults.length === 0) {
        send("copyText", { text: currentCalcAnswer });
        showToast(`${currentCalcAnswer} panoya kopyalandı`);
        return;
      }
      const chosen = state.searchResults[state.selectedSearchIdx];
      if (chosen) {
        send("launchPath", { path: chosen.path, args: chosen.arguments || "" });
      } else if (e.target.value.trim()) {
        send("webSearch", { query: e.target.value.trim(), engine: "google" });
      }
    } else if (e.key === "Escape") {
      send("collapse");
    }
  });

  el("btnSearchGoogle").addEventListener("click", () => {
    const q = el("searchInput").value.trim();
    if (q) send("webSearch", { query: q, engine: "google" });
  });
  el("btnSearchYoutube").addEventListener("click", () => {
    const q = el("searchInput").value.trim();
    if (q) send("webSearch", { query: q, engine: "youtube" });
  });

  // --- TAB 4: FILE SHELF & CLIPBOARD ---
  const SHELF_SVGS = {
    pip: `<svg class="v-ico" viewBox="0 0 24 24"><rect x="3" y="4" width="18" height="14" rx="2"/><rect x="12" y="10" width="7" height="6" rx="1" fill="currentColor" fill-opacity="0.28"/></svg>`,
    convert: `<svg class="v-ico" viewBox="0 0 24 24"><polyline points="17 1 21 5 17 9"/><path d="M3 11V9a4 4 0 0 1 4-4h14"/><polyline points="7 23 3 19 7 15"/><path d="M21 13v2a4 4 0 0 1-4 4H3"/></svg>`,
    qr: `<svg class="v-ico" viewBox="0 0 24 24"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><path d="M14 14h3v3h-3zM18 18h3v3h-3zM18 14h3"/></svg>`
  };

  function renderShelf(files) {
    state.shelfFiles = files || [];
    const box = el("shelfDropZone");
    box.innerHTML = "";
    if (state.shelfFiles.length === 0) {
      box.innerHTML = `<div class="empty-hint">Dosyaları buraya sürükleyip bırakın<br/>veya "+ Ekle" ile geçici rafa koyun.</div>`;
      return;
    }

    state.shelfFiles.forEach((f) => {
      const row = document.createElement("div");
      row.className = "shelf-row";

      // Top line: Icon + Full Filename & Size/Time + Remove button
      const top = document.createElement("div");
      top.className = "shelf-top";

      const icoBox = document.createElement("div");
      icoBox.className = "shelf-ico-box";
      if (f.iconBase64) {
        const img = document.createElement("img");
        img.src = f.iconBase64;
        icoBox.appendChild(img);
      } else {
        icoBox.innerHTML = SVG_ICONS.folder;
      }

      const extMatch = (f.name || "").match(/\.([a-z0-9]{1,5})$/i);
      const extLabel = f.isDirectory ? "KLASÖR" : (extMatch ? extMatch[1].toUpperCase() : "DOSYA");

      const meta = document.createElement("div");
      meta.className = "shelf-meta";
      meta.title = `${f.name}\nAçmak için tıklayın`;
      meta.innerHTML = `
        <div class="shelf-fn"></div>
        <div class="shelf-sub"><span class="shelf-ext-badge">${extLabel}</span><span></span></div>
      `;
      meta.querySelector(".shelf-fn").textContent = f.name;
      meta.querySelector(".shelf-sub span:last-child").textContent = `${f.sizeText} • ${f.addedAt}`;
      meta.addEventListener("click", () => send("launchPath", { path: f.path }));

      const btnDel = document.createElement("button");
      btnDel.className = "sh-ico-btn danger";
      btnDel.title = "Raftan Kaldır";
      btnDel.innerHTML = SVG_ICONS.close;
      btnDel.addEventListener("click", () => send("removeShelfFile", { id: f.id }));

      top.append(icoBox, meta, btnDel);
      row.appendChild(top);

      // Bottom line: Crisp Vector Action Pills (left) + Quick File Utilities (right)
      const actions = document.createElement("div");
      actions.className = "shelf-actions";

      const actLeft = document.createElement("div");
      actLeft.className = "shelf-act-left";

      const isImgFile = /\.(webp|png|jpe?g|bmp|gif)$/i.test(f.name || "");
      if (isImgFile && state.settings.enableFloatingPip !== false) {
        const btnPip = document.createElement("button");
        btnPip.className = "sh-pill-btn";
        btnPip.innerHTML = `${SHELF_SVGS.pip}<span>PiP</span>`;
        btnPip.title = "Görseli Masaüstünde Yüzen Kart (PiP) Olarak Sabitle";
        btnPip.addEventListener("click", () => send("spawnPipImage", { path: f.path }));
        actLeft.appendChild(btnPip);
      }

      if (isImgFile && state.settings.enableImageConverter !== false) {
        const btnConv = document.createElement("button");
        btnConv.className = "sh-pill-btn accent";
        btnConv.innerHTML = `${SHELF_SVGS.convert}<span>Dönüştür</span>`;
        btnConv.title = "PNG / JPG / WEBP Dönüştürücüde Aç";
        btnConv.addEventListener("click", () => {
          send("loadConvertImageByPath", { path: f.path });
          switchTab("tools");
          el("subtoolBtnConverter")?.click();
        });
        actLeft.appendChild(btnConv);
      }

      if (state.settings.enableWifiDrop !== false && !f.isDirectory) {
        const btnWifi = document.createElement("button");
        btnWifi.className = "sh-pill-btn";
        btnWifi.innerHTML = `${SHELF_SVGS.qr}<span>QR</span>`;
        btnWifi.title = "Wi-Fi QR ile Telefona Gönder";
        btnWifi.addEventListener("click", () => {
          switchTab("tools");
          document.querySelector('[data-tool="qrvoice"]')?.click();
          setQrSubMode("wifi");
          send("wifiShareStart", { path: f.path });
        });
        actLeft.appendChild(btnWifi);
      }

      const actRight = document.createElement("div");
      actRight.className = "shelf-act-right";

      const btnCopy = document.createElement("button");
      btnCopy.className = "sh-ico-btn";
      btnCopy.innerHTML = SVG_ICONS.copy;
      btnCopy.title = "Dosyayı Panoya Kopyala";
      btnCopy.addEventListener("click", () => {
        send("copyShelfFileToClipboard", { path: f.path });
        showToast("Dosya panoya kopyalandı");
      });

      const btnOpenDir = document.createElement("button");
      btnOpenDir.className = "sh-ico-btn";
      btnOpenDir.innerHTML = SVG_ICONS.folder;
      btnOpenDir.title = "Klasörde Göster";
      btnOpenDir.addEventListener("click", () => send("revealInExplorer", { path: f.path }));

      actRight.append(btnCopy, btnOpenDir);
      actions.append(actLeft, actRight);
      row.appendChild(actions);

      box.appendChild(row);
    });
  }

  function renderClipboard(items) {
    state.clipboard = items || [];
    const box = el("clipboardList");
    box.innerHTML = "";
    if (state.clipboard.length === 0) {
      box.innerHTML = `<div class="empty-hint">Kopyaladığınız metinler (Ctrl+C)<br/>otomatik olarak burada birikir.</div>`;
      return;
    }

    state.clipboard.forEach((c) => {
      const row = document.createElement("div");
      row.className = "clip-row" + (c.pinned ? " is-pinned" : "");

      const body = document.createElement("div");
      body.className = "clip-body";
      body.title = `${c.text}\n\nTıkla: Panoya Kopyala`;

      const txt = document.createElement("div");
      txt.className = "clip-text";
      txt.textContent = c.text;

      const tm = document.createElement("div");
      tm.className = "clip-time";
      tm.textContent = c.pinned ? `Sabit • ${c.timestamp || ""}` : `${c.timestamp || "Kopyalandı"}`;

      body.append(txt, tm);
      body.addEventListener("click", () => {
        send("copyText", { text: c.text });
        showToast("Panoya kopyalandı");
      });

      const acts = document.createElement("div");
      acts.className = "clip-actions";

      const copyBtn = document.createElement("button");
      copyBtn.className = "sh-ico-btn";
      copyBtn.innerHTML = SVG_ICONS.copy;
      copyBtn.title = "Kopyala";
      copyBtn.addEventListener("click", () => {
        send("copyText", { text: c.text });
        showToast("Panoya kopyalandı");
      });
      acts.appendChild(copyBtn);

      if (state.settings.enableFloatingPip !== false) {
        const floatBtn = document.createElement("button");
        floatBtn.className = "sh-ico-btn";
        floatBtn.innerHTML = SHELF_SVGS.pip;
        floatBtn.title = "Masaüstüne Yüzen Not (PiP) Olarak Bırak";
        floatBtn.addEventListener("click", () => {
          send("spawnPipNote", { title: "Pano Notu", text: c.text, syncQuickNotes: false });
        });
        acts.appendChild(floatBtn);
      }

      const pin = document.createElement("button");
      pin.className = "sh-ico-btn" + (c.pinned ? " active" : "");
      pin.innerHTML = SVG_ICONS.pin;
      pin.title = c.pinned ? "Sabitlemeyi Kaldır" : "Üste Sabitle";
      pin.addEventListener("click", () => send("togglePinClip", { id: c.id }));

      const del = document.createElement("button");
      del.className = "sh-ico-btn danger";
      del.title = "Sil";
      del.innerHTML = SVG_ICONS.close;
      del.addEventListener("click", () => send("deleteClip", { id: c.id }));

      acts.append(pin, del);
      row.append(body, acts);
      box.appendChild(row);
    });
  }

  el("btnPickShelf").addEventListener("click", () => send("pickShelfFiles"));
  el("btnPasteShelf").addEventListener("click", () => send("pasteClipboardFilesToShelf"));
  el("btnClearShelf").addEventListener("click", () => send("clearShelf"));
  el("btnClearClips").addEventListener("click", () => send("clearClips"));

  // Drag & drop files from Windows Explorer anywhere onto the notch
  let dragDepth = 0;
  window.addEventListener("dragenter", (e) => {
    if (e.dataTransfer?.types?.includes("Files")) {
      e.preventDefault();
      dragDepth++;
      el("dragOverlay").classList.remove("hidden");
    }
  });
  window.addEventListener("dragover", (e) => {
    if (e.dataTransfer?.types?.includes("Files")) {
      e.preventDefault();
    }
  });
  window.addEventListener("dragleave", () => {
    dragDepth = Math.max(0, dragDepth - 1);
    if (dragDepth === 0) el("dragOverlay").classList.add("hidden");
  });
  window.addEventListener("drop", (e) => {
    e.preventDefault();
    dragDepth = 0;
    el("dragOverlay").classList.add("hidden");
    const files = Array.from(e.dataTransfer?.files || []);
    if (files.length > 0 && window.chrome?.webview?.postMessageWithAdditionalObjects) {
      const target = state.activeTab === "apps" ? "apps" : "shelf";
      window.chrome.webview.postMessageWithAdditionalObjects({ cmd: "dropFiles", target }, files);
      if (target === "shelf") switchTab("shelf");
      showToast(`${files.length} öğe eklendi`);
    }
  });

  // --- TAB: GEMINI AI (GOOGLE ACCOUNT WEB + API ASSISTANT) ---
  let gemSyncTimer = null;
  function syncGeminiWebNow() {
    const mode = state.settings.geminiMode || "web";
    const shouldShow = state.expanded && !state.alarmModalOpen && state.activeTab === "gemini" && mode === "web";
    if (!shouldShow) {
      send("syncGeminiWeb", { visible: false, x: 0, y: 0, width: 0, height: 0 });
      return;
    }
    const slot = el("geminiWebSlot");
    const r = slot.getBoundingClientRect();
    send("syncGeminiWeb", {
      visible: true,
      x: r.left,
      y: r.top,
      width: r.width,
      height: r.height
    });
  }

  function scheduleGeminiWebSync(delayMs = 0) {
    clearTimeout(gemSyncTimer);
    if (delayMs <= 0) {
      syncGeminiWebNow();
    } else {
      send("syncGeminiWeb", { visible: false, x: 0, y: 0, width: 0, height: 0 });
      gemSyncTimer = setTimeout(syncGeminiWebNow, delayMs);
    }
  }

  function applyGeminiModeUi() {
    const mode = state.settings.geminiMode || "web";
    const isWeb = mode === "web";
    el("btnGemModeWeb").classList.toggle("active", isWeb);
    el("btnGemModeApi").classList.toggle("active", !isWeb);
    el("gemWebControls").classList.toggle("hidden", !isWeb);
    el("gemApiControls").classList.toggle("hidden", isWeb);
    el("geminiWebPane").classList.toggle("active", isWeb);
    el("geminiApiPane").classList.toggle("active", !isWeb);

    if (!isWeb && !state.settings.geminiApiKey) {
      el("geminiKeyDrawer").classList.remove("hidden");
    }
    el("gemModelSelect").value = state.settings.geminiModel || "gemini-2.5-flash";
    el("gemApiKeyInput").value = state.settings.geminiApiKey || "";

    scheduleGeminiWebSync(isWeb ? 40 : 0);
  }

  // --- INTERACTIVE DRAG-RESIZE & HEIGHT PRESETS FOR GEMINI TAB ---
  function cycleGeminiHeightPreset() {
    const { maxH } = getClampedGeminiSize();
    const cur = Number(state.settings.geminiHeight) || 580;
    const mid = Math.min(460, maxH);
    const tall = Math.min(600, maxH);
    const xtall = Math.min(760, maxH);
    const rawPresets = [mid, tall, xtall, maxH];
    const presets = rawPresets.filter((v, idx) => idx === 0 || v > rawPresets[idx - 1] + 20);

    let next = presets.find((p) => p > cur + 20);
    if (!next) next = presets[0];

    shell.classList.add("resizing");
    state.settings.geminiHeight = next;
    syncExpandedHeight();
    reportBounds();
    syncGeminiWebNow();
    requestAnimationFrame(() => shell.classList.remove("resizing"));

    pushSettings();
    showToast(`Gemini yüksekliği: ${Math.round(next)} px`);
  }

  el("btnGemPresetHeightWeb").addEventListener("click", cycleGeminiHeightPreset);
  el("btnGemPresetHeightApi").addEventListener("click", cycleGeminiHeightPreset);

  (() => {
    const bar = el("notchResizeBar");
    const corner = el("notchCornerGrip");
    const hint = el("resizeSizeHint");
    let dragging = false;
    let resizeBoth = false;
    let startX = 0, startY = 0, startW = 720, startH = 580;

    function beginResize(e, bothAxes) {
      if (state.activeTab !== "gemini" || !state.expanded) return;
      e.preventDefault();
      e.stopPropagation();
      dragging = true;
      resizeBoth = bothAxes;
      startX = e.clientX;
      startY = e.clientY;
      const cur = getClampedGeminiSize();
      startW = cur.w;
      startH = cur.h;

      shell.classList.add("resizing");
      bar.setPointerCapture(e.pointerId);
      send("setGeminiResizing", { resizing: true });
      hint.textContent = `${Math.round(startW)} × ${Math.round(startH)}`;
    }

    bar.addEventListener("pointerdown", (e) => {
      const onCorner = e.target === corner || corner.contains(e.target);
      beginResize(e, onCorner);
    });

    bar.addEventListener("pointermove", (e) => {
      if (!dragging) return;
      const maxH = Math.max(400, window.innerHeight - 12);
      const maxW = Math.max(660, window.innerWidth - 20);

      const dy = e.clientY - startY;
      const newH = Math.round(Math.max(360, Math.min(maxH, startH + dy)));
      state.settings.geminiHeight = newH;
      shell.style.height = `${newH}px`;

      if (resizeBoth) {
        // Notch is horizontally centered, so dragging right edge by dx changes total width by 2*dx
        const dx = e.clientX - startX;
        const newW = Math.round(Math.max(640, Math.min(maxW, startW + dx * 2)));
        state.settings.geminiWidth = newW;
        shell.style.width = `${newW}px`;
      }

      hint.textContent = `${Math.round(state.settings.geminiWidth || 720)} × ${newH}`;
      reportBounds();
      syncGeminiWebNow();
    });

    function endResize(e) {
      if (!dragging) return;
      dragging = false;
      try { bar.releasePointerCapture(e.pointerId); } catch {}
      shell.classList.remove("resizing");
      hint.textContent = "";
      send("setGeminiResizing", { resizing: false });
      reportBounds();
      syncGeminiWebNow();
      pushSettings();
    }

    bar.addEventListener("pointerup", endResize);
    bar.addEventListener("pointercancel", endResize);
  })();

  document.querySelectorAll("[data-gmode]").forEach((btn) => {
    btn.addEventListener("click", () => {
      state.settings.geminiMode = btn.dataset.gmode;
      renderHotkeysManager(state.settings.hotkeys || []);
    applyGeminiModeUi();
      pushSettings();
    });
  });

  document.querySelectorAll("[data-gw]").forEach((btn) => {
    btn.addEventListener("click", () => {
      send("geminiWebAction", { action: btn.dataset.gw });
    });
  });

  el("btnToggleGemKey").addEventListener("click", () => {
    const drawer = el("geminiKeyDrawer");
    if (!drawer.classList.contains("hidden") && !drawer.classList.contains("modal-closing")) {
      drawer.classList.add("modal-closing");
      setTimeout(() => {
        drawer.classList.remove("modal-closing");
        drawer.classList.add("hidden");
      }, 175);
    } else {
      drawer.classList.remove("hidden", "modal-closing");
      send("focusWindow");
      el("gemApiKeyInput").focus();
    }
  });

  el("gemApiKeyInput").addEventListener("focus", () => send("focusWindow"));
  el("btnSaveGemKey").addEventListener("click", () => {
    state.settings.geminiApiKey = el("gemApiKeyInput").value.trim();
    pushSettings();
    el("geminiKeyDrawer").classList.add("hidden");
    showToast("Gemini API anahtarı kaydedildi");
  });

  el("btnGetGemKey").addEventListener("click", () => {
    send("launchPath", { path: "https://aistudio.google.com/app/apikey" });
  });

  el("gemModelSelect").addEventListener("change", (e) => {
    state.settings.geminiModel = e.target.value;
    pushSettings();
  });

  function formatSimpleMarkdown(text) {
    const esc = text
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;");

    // Code blocks ```...```
    let html = esc.replace(/```(?:\w+)?\n?([\s\S]*?)```/g, (_, code) => `<pre><code>${code.trim()}</code></pre>`);
    // Inline code `...`
    html = html.replace(/`([^`]+)`/g, "<code>$1</code>");
    // Bold **...**
    html = html.replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>");
    // Line breaks outside pre
    const parts = html.split(/(<pre>[\s\S]*?<\/pre>)/g);
    return parts.map((p) => (p.startsWith("<pre>") ? p : p.replace(/\n/g, "<br/>"))).join("");
  }

  function appendGeminiBubble(role, text, isError = false) {
    const list = el("geminiChatList");
    list.querySelector(".gem-welcome")?.remove();

    const msg = document.createElement("div");
    msg.className = `gem-msg ${role}` + (isError ? " error" : "");

    const content = document.createElement("div");
    content.innerHTML = role === "model" ? formatSimpleMarkdown(text) : "";
    if (role !== "model") content.textContent = text;
    msg.appendChild(content);

    if (role === "model" && !isError) {
      const foot = document.createElement("div");
      foot.className = "gem-msg-foot";
      const cp = document.createElement("button");
      cp.className = "gem-copy-btn";
      cp.textContent = "📋 Kopyala";
      cp.addEventListener("click", () => {
        send("copyText", { text });
        showToast("Yanıt kopyalandı");
      });
      foot.appendChild(cp);
      msg.appendChild(foot);
    }

    list.appendChild(msg);
    list.scrollTop = list.scrollHeight;
    return msg;
  }

  let thinkingBubble = null;
  function sendGeminiApiPrompt() {
    if (state.gemBusy) return;
    const inp = el("gemPromptInput");
    const prompt = inp.value.trim();
    if (!prompt && !state.pendingGemImageB64) return;

    const shownPrompt = state.pendingGemImageB64
      ? `📸 [Ekran Görüntüsü] ${prompt || "Bu ekran görüntüsünü analiz et."}`
      : prompt;
    appendGeminiBubble("user", shownPrompt);

    const imgToSend = state.pendingGemImageB64;
    inp.value = "";
    state.pendingGemImageB64 = null;
    el("geminiAttachBar").classList.add("hidden");

    state.gemBusy = true;
    thinkingBubble = appendGeminiBubble("model", "✨ Gemini düşünüyor...");
    send("geminiApiSend", { prompt, imageBase64: imgToSend });
  }

  el("gemPromptInput").addEventListener("focus", () => send("focusWindow"));
  el("gemPromptInput").addEventListener("keydown", (e) => {
    if (e.key === "Enter") {
      e.preventDefault();
      sendGeminiApiPrompt();
    }
  });
  el("btnGemSend").addEventListener("click", sendGeminiApiPrompt);

  el("btnGemCapture").addEventListener("click", () => send("geminiCaptureScreen"));
  el("btnRemoveGemAttach").addEventListener("click", () => {
    state.pendingGemImageB64 = null;
    el("geminiAttachBar").classList.add("hidden");
  });

  el("btnGemClip").addEventListener("click", () => send("geminiGetClipboard"));

  el("btnClearGemChat").addEventListener("click", () => {
    send("geminiApiClear");
    el("geminiChatList").innerHTML = `
      <div class="gem-welcome">
        <div class="gem-welcome-ico">✨</div>
        <div class="gem-welcome-title">Sohbet Temizlendi</div>
        <div class="gem-welcome-sub">Yeni bir soru sorabilir veya ekran görüntüsü gönderebilirsin.</div>
      </div>`;
  });

  // --- TAB 5: TOOLS (POMODORO, NOTES/TODOS, COLOR PICKER, AMBIENT, VAULT, SCREENTIME, MIRROR) ---
  document.querySelectorAll(".subtool-btn").forEach((b) => {
    b.addEventListener("click", () => {
      document.querySelectorAll(".subtool-btn").forEach((x) => x.classList.toggle("active", x === b));
      document.querySelectorAll(".subtool-pane").forEach((p) => p.classList.toggle("active", p.id === `tool-${b.dataset.tool}`));
      if (b.dataset.tool !== "mirror" && state.mirrorStream) stopMirror();
      if (b.dataset.tool === "screentime") send("getScreenTime");
      if (b.dataset.tool === "qrvoice") send("voiceCheckMic");
    });
  });

  // Pomodoro
  const POMO_CIRC = 301.6;
  function renderPomodoro() {
    const txt = formatTime(state.pomoRemainSec);
    el("pomoTimeText").textContent = txt;
    el("pomoModeLbl").textContent = state.pomoLabel;
    const ratio = state.pomoTotalSec > 0 ? state.pomoRemainSec / state.pomoTotalSec : 0;
    el("pomoProgressCircle").style.strokeDashoffset = String(POMO_CIRC * (1 - ratio));
    el("btnPomoStart").textContent = state.pomoRunning ? "Duraklat" : "Başlat";

    const badge = el("compactTimerBadge");
    badge.textContent = `⏱ ${txt}`;
    badge.classList.toggle("hidden", !state.pomoRunning);
  }

  function playChime() {
    try {
      const ctx = new AudioContext();
      [523.25, 659.25, 783.99, 1046.5].forEach((freq, i) => {
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.type = "sine";
        osc.frequency.value = freq;
        gain.gain.setValueAtTime(0.16, ctx.currentTime + i * 0.14);
        gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + i * 0.14 + 0.45);
        osc.connect(gain).connect(ctx.destination);
        osc.start(ctx.currentTime + i * 0.14);
        osc.stop(ctx.currentTime + i * 0.14 + 0.46);
      });
    } catch {}
  }

  setInterval(() => {
    if (!state.pomoRunning) return;
    if (state.pomoRemainSec > 0) {
      state.pomoRemainSec--;
      renderPomodoro();
    } else {
      state.pomoRunning = false;
      renderPomodoro();
      playChime();
      showToast(`${state.pomoLabel} süresi tamamlandı!`);
    }
  }, 1000);

  document.querySelectorAll("[data-pomo]").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll("[data-pomo]").forEach((x) => x.classList.toggle("active", x === btn));
      const mins = Number(btn.dataset.pomo);
      state.pomoRunning = false;
      state.pomoTotalSec = mins * 60;
      state.pomoRemainSec = mins * 60;
      state.pomoLabel = btn.dataset.label;
      renderPomodoro();
    });
  });

  el("btnPomoStart").addEventListener("click", () => {
    state.pomoRunning = !state.pomoRunning;
    renderPomodoro();
  });
  el("btnPomoReset").addEventListener("click", () => {
    state.pomoRunning = false;
    state.pomoRemainSec = state.pomoTotalSec;
    renderPomodoro();
  });
  el("btnPomoPlus").addEventListener("click", () => {
    state.pomoTotalSec += 60;
    state.pomoRemainSec += 60;
    renderPomodoro();
  });
  el("btnPomoMinus").addEventListener("click", () => {
    if (state.pomoRemainSec > 60) {
      state.pomoTotalSec = Math.max(60, state.pomoTotalSec - 60);
      state.pomoRemainSec = Math.max(60, state.pomoRemainSec - 60);
      renderPomodoro();
    }
  });

  // Quick Notes & Todos + Floating Desktop Sticky Note (PiP)
  el("btnFloatQuickNote").addEventListener("click", () => {
    send("spawnPipNote", {
      title: "Hızlı Not",
      text: el("quickNotesArea").value || "",
      syncQuickNotes: true
    });
  });
  el("btnCloseAllPips").addEventListener("click", () => send("closeAllPipWindows"));

  let notesTimer = null;
  el("quickNotesArea").addEventListener("focus", () => send("focusWindow"));
  el("quickNotesArea").addEventListener("input", (e) => {
    clearTimeout(notesTimer);
    notesTimer = setTimeout(() => send("saveNotes", { text: e.target.value }), 350);
  });

  function renderTodos() {
    renderAgendaWidget();
    const list = el("todoList");
    list.innerHTML = "";
    if (state.todos.length === 0 && state.reminders.length === 0) {
      list.innerHTML = `<div class="empty-hint">Henüz görev veya saatli hatırlatıcı yok.</div>`;
      return;
    }

    // Render Scheduled Alarms / Reminders at top
    state.reminders.forEach((rem) => {
      const row = document.createElement("div");
      row.className = "todo-item" + (!rem.enabled ? " done" : "");

      const chk = document.createElement("input");
      chk.type = "checkbox";
      chk.checked = rem.enabled;
      chk.addEventListener("change", () => {
        rem.enabled = chk.checked;
        send("saveReminders", { reminders: state.reminders });
        renderTodos();
      });

      const sp = document.createElement("span");
      sp.textContent = `⏰ [${rem.timeHHmm}] ${rem.text}`;

      const del = document.createElement("button");
      del.className = "tiny-btn ico-only";
      del.innerHTML = SVG_ICONS.close;
      del.addEventListener("click", () => {
        state.reminders = state.reminders.filter((x) => x.id !== rem.id);
        send("saveReminders", { reminders: state.reminders });
        renderTodos();
      });

      row.append(chk, sp, del);
      list.appendChild(row);
    });

    state.todos.forEach((t) => {
      const row = document.createElement("div");
      row.className = "todo-item" + (t.done ? " done" : "");

      const chk = document.createElement("input");
      chk.type = "checkbox";
      chk.checked = t.done;
      chk.addEventListener("change", () => {
        t.done = chk.checked;
        send("saveTodos", { todos: state.todos });
        renderTodos();
      });

      const sp = document.createElement("span");
      sp.textContent = t.text;

      const del = document.createElement("button");
      del.className = "tiny-btn ico-only";
      del.innerHTML = SVG_ICONS.close;
      del.addEventListener("click", () => {
        state.todos = state.todos.filter((x) => x.id !== t.id);
        send("saveTodos", { todos: state.todos });
        renderTodos();
      });

      row.append(chk, sp, del);
      list.appendChild(row);
    });
  }

  function addTodoFromInput() {
    const inp = el("todoInput");
    const val = inp.value.trim();
    if (!val) return;
    state.todos.unshift({ id: crypto.randomUUID(), text: val, done: false });
    inp.value = "";
    send("saveTodos", { todos: state.todos });
    renderTodos();
  }

  function addReminderFromInput() {
    const inp = el("todoInput");
    const timeVal = el("remTimeInput").value || "18:00";
    const textVal = inp.value.trim() || "Hatırlatıcı";
    state.reminders.unshift({
      id: crypto.randomUUID(),
      text: textVal,
      timeHHmm: timeVal,
      enabled: true,
      lastTriggeredDate: ""
    });
    inp.value = "";
    send("saveReminders", { reminders: state.reminders });
    renderTodos();
    showToast(`⏰ ${timeVal} için alarm kuruldu`);
  }

  el("todoInput").addEventListener("focus", () => send("focusWindow"));
  el("todoInput").addEventListener("keydown", (e) => { if (e.key === "Enter") addTodoFromInput(); });
  el("btnAddTodo").addEventListener("click", addTodoFromInput);
  el("btnAddReminder").addEventListener("click", addReminderFromInput);

  // Screen OCR Controls
  el("ocrResultArea").addEventListener("focus", () => send("focusWindow"));
  el("btnStartOcr").addEventListener("click", () => send("runScreenOcr"));
  el("btnCopyOcr").addEventListener("click", () => {
    const txt = el("ocrResultArea").value.trim();
    if (txt) {
      send("copyText", { text: txt });
      showToast("OCR metni kopyalandı");
    }
  });

  // --- PHONE QR & BIDIRECTIONAL WI-FI FILE SHARE (AIRDROP) ---
  function updateQrImage(rawText) {
    const txt = (rawText || "").trim();
    const img = el("qrCodeImg");
    const ph = el("qrPlaceholder");
    if (!txt) {
      img.classList.add("hidden");
      ph.classList.remove("hidden");
      return;
    }
    const encoded = encodeURIComponent(txt.slice(0, 900));
    img.src = `https://api.qrserver.com/v1/create-qr-code/?size=200x200&margin=4&data=${encoded}`;
    img.onload = () => {
      img.classList.remove("hidden");
      ph.classList.add("hidden");
    };
  }

  function setQrSubMode(mode) {
    state.qrMode = mode;
    const isWifi = mode === "wifi";
    el("btnQrModeText").classList.toggle("active", !isWifi);
    el("btnQrModeWifi").classList.toggle("active", isWifi);
    el("qrTextCol").classList.toggle("hidden", isWifi);
    el("qrWifiCol").classList.toggle("hidden", !isWifi);
    el("btnQrFromClip").classList.toggle("hidden", isWifi);
    if (isWifi) {
      if (state.wifiShareActive && state.wifiShareUrl) {
        updateQrImage(state.wifiShareUrl);
      } else {
        send("wifiShareStart", {});
      }
    } else {
      updateQrImage(el("qrTextInput").value);
    }
  }

  el("btnQrModeText").addEventListener("click", () => setQrSubMode("text"));
  el("btnQrModeWifi").addEventListener("click", () => setQrSubMode("wifi"));
  el("btnWifiPickFile").addEventListener("click", () => send("wifiSharePickFile"));
  el("btnWifiOpenReceive").addEventListener("click", () => send("wifiShareStart", {}));
  el("btnWifiFolder").addEventListener("click", () => send("wifiOpenReceiveFolder"));
  el("btnWifiStop").addEventListener("click", () => send("wifiShareStop"));

  let qrTimer = null;
  el("qrTextInput").addEventListener("focus", () => send("focusWindow"));
  el("qrTextInput").addEventListener("input", (e) => {
    clearTimeout(qrTimer);
    qrTimer = setTimeout(() => updateQrImage(e.target.value), 220);
  });
  el("btnQrFromClip").addEventListener("click", () => {
    const latest = state.clipboard[0]?.text || "";
    if (latest) {
      setQrSubMode("text");
      el("qrTextInput").value = latest;
      updateQrImage(latest);
      showToast("Pano metninden QR üretildi");
    } else {
      send("geminiGetClipboard");
      state._qrWantsClipboard = true;
    }
  });

  // --- MICROPHONE DETECTION + SIMULTANEOUS SPEECH-TO-TEXT & .WAV VOICE RECORDER ---
  function updateMicStatusUi(st) {
    if (!st) return;
    state.micStatus = st;
    const badge = el("micStatusBadge");
    if (!badge) return;
    if (st.hasMic) {
      badge.classList.remove("no-mic");
      badge.textContent = `🎙️ ${st.deviceName || "Mikrofon Hazır"}`;
      badge.title = `Algılanan Mikrofon: ${st.deviceName || "Varsayılan"} (Yenilemek için tıkla)`;
      el("btnVoiceRec").disabled = false;
      el("btnWinHDictate").disabled = false;
    } else {
      badge.classList.add("no-mic");
      badge.textContent = "🎙️ Mikrofon Yok";
      badge.title = "Takılı mikrofon algılanamadı (Yeniden kontrol için tıkla)";
      el("btnVoiceRec").disabled = true;
      el("btnWinHDictate").disabled = true;
    }
  }

  el("micStatusBadge").addEventListener("click", () => send("voiceCheckMic"));
  el("voiceTranscriptArea").addEventListener("focus", () => send("focusWindow"));

  let sttRec = null;
  let sttBaseText = "";
  let sttKeepAlive = false;

  function startBrowserSpeechToText() {
    const SR = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SR) {
      triggerWinHDictationFallback();
      return;
    }
    stopBrowserSpeechToText();
    try {
      sttRec = new SR();
      sttRec.lang = "tr-TR";
      sttRec.continuous = true;
      sttRec.interimResults = true;
      sttBaseText = el("voiceTranscriptArea").value.trim();
      sttKeepAlive = true;

      sttRec.onstart = () => {
        el("voiceSttHint").textContent = "🟢 Türkçe konuşmanız yazıya çevriliyor...";
      };

      sttRec.onresult = (event) => {
        let finalChunk = "";
        let interimChunk = "";
        for (let i = event.resultIndex; i < event.results.length; i++) {
          const piece = event.results[i][0].transcript;
          if (event.results[i].isFinal) finalChunk += piece + " ";
          else interimChunk += piece;
        }
        if (finalChunk.trim()) {
          sttBaseText = (sttBaseText ? sttBaseText + " " : "") + finalChunk.trim();
        }
        el("voiceTranscriptArea").value = [sttBaseText, interimChunk.trim()].filter(Boolean).join(" ");
        el("voiceTranscriptArea").scrollTop = el("voiceTranscriptArea").scrollHeight;
      };

      sttRec.onerror = (ev) => {
        if (ev.error === "network" || ev.error === "service-not-allowed" || ev.error === "not-allowed") {
          sttKeepAlive = false;
          triggerWinHDictationFallback();
        }
      };

      sttRec.onend = () => {
        if (sttKeepAlive && state.voiceRecording) {
          try { sttRec.start(); } catch {}
        }
      };

      sttRec.start();
    } catch {
      triggerWinHDictationFallback();
    }
  }

  function stopBrowserSpeechToText() {
    sttKeepAlive = false;
    if (sttRec) {
      try { sttRec.stop(); } catch {}
      sttRec = null;
    }
    el("voiceSttHint").textContent = "Ses (.wav) + Metin (.txt)";
  }

  function triggerWinHDictationFallback() {
    el("voiceSttHint").textContent = "🎙️ Windows Türkçe Dikte (Win+H) aktif...";
    const area = el("voiceTranscriptArea");
    area.focus();
    send("voiceStartDictationWinH");
  }

  el("btnWinHDictate").addEventListener("click", () => {
    if (!state.micStatus.hasMic) {
      showToast("Takılı mikrofon algılanamadı");
      return;
    }
    triggerWinHDictationFallback();
  });

  el("btnCopyVoiceText").addEventListener("click", () => {
    const txt = el("voiceTranscriptArea").value.trim();
    if (!txt) {
      showToast("Kopyalanacak metin yok");
      return;
    }
    send("copyText", { text: txt });
    showToast("Ses metni panoya kopyalandı");
  });

  function renderVoiceNotes(notes) {
    state.voiceNotes = notes || [];
    const box = el("voiceNotesList");
    box.innerHTML = "";
    if (state.voiceNotes.length === 0) {
      box.innerHTML = `<div class="empty-hint" style="padding:8px">Kayıtlı sesli not yok. "● Ses + Yazı" ile hem sesi (.wav) hem yazıyı kaydedin.</div>`;
      return;
    }
    state.voiceNotes.forEach((n) => {
      const row = document.createElement("div");
      row.className = "shelf-row";
      const info = document.createElement("div");
      info.className = "sr-text";
      info.style.cursor = "pointer";
      info.innerHTML = `<div class="sr-name"></div><div class="sr-sub"></div>`;
      info.querySelector(".sr-name").textContent = n.transcriptText
        ? `📝 ${n.transcriptText}`
        : `🔊 ${n.fileName}`;
      info.querySelector(".sr-sub").textContent = `${n.createdAt} • ${n.sizeText} • Dinlemek için tıkla`;
      info.title = n.transcriptText ? `${n.fileName}\nMetin: ${n.transcriptText}` : n.fileName;
      info.addEventListener("click", () => send("launchPath", { path: n.fullPath }));
      row.appendChild(info);

      if (n.transcriptText) {
        const cp = document.createElement("button");
        cp.className = "tiny-btn ico-only";
        cp.innerHTML = SVG_ICONS.copy;
        cp.title = "Kaydedilen konuşma metnini kopyala";
        cp.addEventListener("click", () => {
          el("voiceTranscriptArea").value = n.transcriptText;
          send("copyText", { text: n.transcriptText });
          showToast("Konuşma metni kopyalandı");
        });
        row.appendChild(cp);
      }

      const del = document.createElement("button");
      del.className = "tiny-btn ico-only";
      del.innerHTML = SVG_ICONS.close;
      del.addEventListener("click", () => send("voiceDeleteNote", { path: n.fullPath }));

      row.appendChild(del);
      box.appendChild(row);
    });
  }

  el("btnVoiceRec").addEventListener("click", () => {
    if (state.voiceRecording) {
      stopBrowserSpeechToText();
      const transcript = el("voiceTranscriptArea").value.trim();
      send("voiceRecordToggle", { transcript });
    } else {
      if (!state.micStatus.hasMic) {
        showToast("Mikrofon bulunamadı");
        return;
      }
      send("voiceRecordToggle", {});
      startBrowserSpeechToText();
    }
  });
  el("btnVoiceFolder").addEventListener("click", () => send("voiceOpenFolder"));

  // --- QUICK SCREEN VIDEO RECORDER (.WEBM) ---
  let screenMediaRecorder = null;
  let screenStream = null;
  let screenChunks = [];
  let screenRecTimer = null;

  function syncCompactRecBadge() {
    const recBadge = el("compactRecBadge");
    if (state.screenRecActive) {
      const txt = formatTime(state.screenRecSec);
      recBadge.textContent = `🎥 ${txt}`;
      recBadge.title = "Ekran kaydını durdurmak ve kaydetmek için tıklayın";
      recBadge.style.cursor = "pointer";
      recBadge.classList.remove("hidden");
      el("btnScreenVideoRec").textContent = `■ Durdur (${txt})`;
      el("btnScreenVideoRec").classList.add("active");
    } else if (state.voiceRecording) {
      const txt = formatTime(state.voiceElapsedSec);
      recBadge.textContent = `● ${txt}`;
      recBadge.style.cursor = "default";
      recBadge.classList.remove("hidden");
      el("btnScreenVideoRec").textContent = "🎥 Ekran";
      el("btnScreenVideoRec").classList.remove("active");
    } else {
      recBadge.classList.add("hidden");
      el("btnScreenVideoRec").textContent = "🎥 Ekran";
      el("btnScreenVideoRec").classList.remove("active");
    }
  }

  el("compactRecBadge").addEventListener("click", (e) => {
    if (state.screenRecActive) {
      e.stopPropagation();
      stopScreenVideoRecording();
    }
  });

  async function toggleScreenVideoRecording() {
    if (state.screenRecActive) {
      stopScreenVideoRecording();
      return;
    }
    try {
      let stream;
      try {
        stream = await navigator.mediaDevices.getDisplayMedia({
          video: { frameRate: 30 },
          audio: true
        });
      } catch {
        stream = await navigator.mediaDevices.getDisplayMedia({ video: true });
      }
      screenStream = stream;
      screenChunks = [];
      const mime = MediaRecorder.isTypeSupported("video/webm;codecs=vp9")
        ? "video/webm;codecs=vp9"
        : "video/webm";
      screenMediaRecorder = new MediaRecorder(stream, { mimeType: mime });

      screenMediaRecorder.ondataavailable = (ev) => {
        if (ev.data && ev.data.size > 0) screenChunks.push(ev.data);
      };

      screenMediaRecorder.onstop = () => {
        clearInterval(screenRecTimer);
        state.screenRecActive = false;
        syncCompactRecBadge();
        if (screenStream) {
          screenStream.getTracks().forEach((t) => t.stop());
          screenStream = null;
        }
        if (screenChunks.length > 0) {
          const blob = new Blob(screenChunks, { type: "video/webm" });
          screenChunks = [];
          const reader = new FileReader();
          reader.onloadend = () => {
            if (typeof reader.result === "string") {
              send("saveScreenVideo", { base64Data: reader.result });
            }
          };
          reader.readAsDataURL(blob);
        }
      };

      stream.getVideoTracks()[0]?.addEventListener("ended", () => {
        if (state.screenRecActive) stopScreenVideoRecording();
      });

      screenMediaRecorder.start(400);
      state.screenRecActive = true;
      state.screenRecSec = 0;
      syncCompactRecBadge();
      clearInterval(screenRecTimer);
      screenRecTimer = setInterval(() => {
        state.screenRecSec++;
        syncCompactRecBadge();
      }, 1000);

      if (!state.pinned) send("collapse");
      showToast("🎥 Ekran video kaydı başladı");
    } catch {
      showToast("Ekran kaydı iptal edildi");
    }
  }

  function stopScreenVideoRecording() {
    if (screenMediaRecorder && screenMediaRecorder.state !== "inactive") {
      try { screenMediaRecorder.stop(); } catch {}
    }
  }

  el("btnScreenVideoRec").addEventListener("click", toggleScreenVideoRecording);
  el("btnQaScreenRec").addEventListener("click", toggleScreenVideoRecording);

  // --- BUILT-IN PROCEDURAL AMBIENT FOCUS SOUND STUDIO (WEBAUDIO) ---
  let ambCtx = null;
  const ambChannels = {};

  function createNoiseBuffer(ctx, type = "pink", seconds = 4) {
    const len = ctx.sampleRate * seconds;
    const buf = ctx.createBuffer(2, len, ctx.sampleRate);
    for (let ch = 0; ch < 2; ch++) {
      const out = buf.getChannelData(ch);
      let b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0, lastOut = 0;
      for (let i = 0; i < len; i++) {
        const white = Math.random() * 2 - 1;
        if (type === "brown") {
          out[i] = (lastOut + 0.02 * white) / 1.02;
          lastOut = out[i];
          out[i] *= 3.2;
        } else if (type === "crackle") {
          const base = (lastOut + 0.03 * white) / 1.03;
          lastOut = base;
          const spark = Math.random() > 0.9986 ? (Math.random() * 0.95) : 0;
          out[i] = base * 2.1 + spark;
        } else {
          b0 = 0.99886 * b0 + white * 0.0555179;
          b1 = 0.99332 * b1 + white * 0.0750759;
          b2 = 0.96900 * b2 + white * 0.1538520;
          b3 = 0.86650 * b3 + white * 0.3104856;
          b4 = 0.55000 * b4 + white * 0.5329522;
          b5 = -0.7616 * b5 - white * 0.0168980;
          out[i] = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11;
          b6 = white * 0.115926;
        }
      }
    }
    return buf;
  }

  function ensureAmbientChannel(kind) {
    if (!ambCtx) ambCtx = new AudioContext();
    if (ambCtx.state === "suspended") ambCtx.resume();
    if (ambChannels[kind]) return ambChannels[kind];

    const gain = ambCtx.createGain();
    gain.gain.value = 0;
    gain.connect(ambCtx.destination);

    if (kind === "rain") {
      const src = ambCtx.createBufferSource();
      src.buffer = createNoiseBuffer(ambCtx, "pink", 5);
      src.loop = true;
      const lp = ambCtx.createBiquadFilter();
      lp.type = "lowpass";
      lp.frequency.value = 2600;
      src.connect(lp).connect(gain);
      src.start();
      ambChannels[kind] = { gain };
    } else if (kind === "fire") {
      const src = ambCtx.createBufferSource();
      src.buffer = createNoiseBuffer(ambCtx, "crackle", 5);
      src.loop = true;
      const lp = ambCtx.createBiquadFilter();
      lp.type = "lowpass";
      lp.frequency.value = 1350;
      src.connect(lp).connect(gain);
      src.start();
      ambChannels[kind] = { gain };
    } else if (kind === "wind") {
      const src = ambCtx.createBufferSource();
      src.buffer = createNoiseBuffer(ambCtx, "pink", 5);
      src.loop = true;
      const bp = ambCtx.createBiquadFilter();
      bp.type = "bandpass";
      bp.frequency.value = 420;
      bp.Q.value = 3.5;
      const lfo = ambCtx.createOscillator();
      const lfoGain = ambCtx.createGain();
      lfo.frequency.value = 0.13;
      lfoGain.gain.value = 240;
      lfo.connect(lfoGain).connect(bp.frequency);
      lfo.start();
      src.connect(bp).connect(gain);
      src.start();
      ambChannels[kind] = { gain };
    } else if (kind === "thunder") {
      const src = ambCtx.createBufferSource();
      src.buffer = createNoiseBuffer(ambCtx, "brown", 6);
      src.loop = true;
      const lp = ambCtx.createBiquadFilter();
      lp.type = "lowpass";
      lp.frequency.value = 105;
      src.connect(lp).connect(gain);
      src.start();
      ambChannels[kind] = { gain };
    } else if (kind === "focus") {
      const src = ambCtx.createBufferSource();
      src.buffer = createNoiseBuffer(ambCtx, "brown", 5);
      src.loop = true;
      const lp = ambCtx.createBiquadFilter();
      lp.type = "lowpass";
      lp.frequency.value = 520;
      const oscL = ambCtx.createOscillator();
      const oscR = ambCtx.createOscillator();
      const toneGain = ambCtx.createGain();
      oscL.frequency.value = 110;
      oscR.frequency.value = 120; // 10Hz Alpha Focus wave
      toneGain.gain.value = 0.04;
      oscL.connect(toneGain);
      oscR.connect(toneGain);
      toneGain.connect(gain);
      oscL.start();
      oscR.start();
      src.connect(lp).connect(gain);
      src.start();
      ambChannels[kind] = { gain };
    }
    return ambChannels[kind];
  }

  document.querySelectorAll("[data-amb]").forEach((slider) => {
    slider.addEventListener("input", () => {
      const kind = slider.dataset.amb;
      const pct = Number(slider.value) || 0;
      el(`ambVal_${kind}`).textContent = `${pct}%`;
      if (pct > 0) {
        const ch = ensureAmbientChannel(kind);
        ch.gain.gain.setTargetAtTime((pct / 100) * 0.42, ambCtx.currentTime, 0.08);
      } else if (ambChannels[kind] && ambCtx) {
        ambChannels[kind].gain.gain.setTargetAtTime(0, ambCtx.currentTime, 0.08);
      }
    });
  });

  el("btnStopAllAmbient").addEventListener("click", () => {
    document.querySelectorAll("[data-amb]").forEach((s) => {
      s.value = "0";
      el(`ambVal_${s.dataset.amb}`).textContent = "0%";
    });
    if (ambCtx) {
      Object.values(ambChannels).forEach((c) => c.gain.gain.setTargetAtTime(0, ambCtx.currentTime, 0.05));
      setTimeout(() => { try { ambCtx.suspend(); } catch {} }, 180);
    }
    showToast("Ambiyans sesleri durduruldu");
  });

  // --- QUICK COPY SNIPPETS & PIN-ENCRYPTED SECRET VAULT ---
  function renderSnippets() {
    const box = el("snippetsList");
    box.innerHTML = "";
    if (!state.quickSnippets || state.quickSnippets.length === 0) {
      box.innerHTML = `<div class="empty-hint" style="padding:10px">IBAN, E-Posta, Ev/İş Adresi gibi sık kullandığınız bilgileri ekleyin; tek tıkla kopyalayın.</div>`;
      return;
    }
    state.quickSnippets.forEach((sn) => {
      const row = document.createElement("div");
      row.className = "shelf-row";
      row.style.cursor = "pointer";

      const badge = document.createElement("span");
      badge.className = "cal-ev-time note-only";
      badge.textContent = sn.label || "Şablon";

      const val = document.createElement("div");
      val.className = "clip-text";
      val.textContent = sn.value;
      val.title = "Kopyalamak için tıkla";

      const copyNow = () => {
        send("copyText", { text: sn.value });
        showToast(`📋 ${sn.label} kopyalandı`);
      };
      badge.addEventListener("click", copyNow);
      val.addEventListener("click", copyNow);

      const del = document.createElement("button");
      del.className = "tiny-btn ico-only";
      del.innerHTML = SVG_ICONS.close;
      del.addEventListener("click", (e) => {
        e.stopPropagation();
        state.quickSnippets = state.quickSnippets.filter((x) => x.id !== sn.id);
        send("saveSnippets", { snippets: state.quickSnippets });
        renderSnippets();
      });

      if (state.settings.enableFloatingPip !== false) {
        const floatBtn = document.createElement("button");
        floatBtn.className = "tiny-btn ico-only";
        floatBtn.textContent = "📌";
        floatBtn.title = "Bu Şablonu Masaüstüne Yüzen Kart Olarak Bırak";
        floatBtn.addEventListener("click", (e) => {
          e.stopPropagation();
          send("spawnPipNote", { title: sn.label || "Şablon", text: sn.value, syncQuickNotes: false });
        });
        row.append(badge, val, floatBtn, del);
      } else {
        row.append(badge, val, del);
      }
      box.appendChild(row);
    });
  }

  function addSnippetFromInputs() {
    const lbl = el("snipLabelInp").value.trim() || "Şablon";
    const val = el("snipValInp").value.trim();
    if (!val) {
      showToast("Kopyalanacak metni girin");
      return;
    }
    state.quickSnippets.unshift({ id: crypto.randomUUID(), label: lbl, value: val });
    el("snipLabelInp").value = "";
    el("snipValInp").value = "";
    send("saveSnippets", { snippets: state.quickSnippets });
    renderSnippets();
    showToast(`${lbl} şablonlara eklendi`);
  }

  el("snipLabelInp").addEventListener("focus", () => send("focusWindow"));
  el("snipValInp").addEventListener("focus", () => send("focusWindow"));
  el("snipValInp").addEventListener("keydown", (e) => { if (e.key === "Enter") addSnippetFromInputs(); });
  el("btnAddSnippet").addEventListener("click", addSnippetFromInputs);

  function syncVaultLockHint() {
    el("vaultLockHint").textContent = state.vaultHasPin
      ? "AES-256 + Windows DPAPI ile korunan kasanızı açmak için PIN kodunuzu girin."
      : "İlk kullanım: Gizli kasanızı oluşturmak için en az 4 haneli bir PIN belirleyin.";
    el("btnVaultUnlock").textContent = state.vaultHasPin ? "Kilidi Aç" : "PIN Oluştur";
  }

  function lockVaultUi() {
    state.vaultUnlockedPin = "";
    el("vaultSecretArea").value = "";
    el("vaultPinInput").value = "";
    el("vaultOpenBox").classList.add("hidden");
    el("btnVaultLock").classList.add("hidden");
    el("vaultLockBox").classList.remove("hidden");
    syncVaultLockHint();
  }

  el("vaultPinInput").addEventListener("focus", () => send("focusWindow"));
  el("vaultSecretArea").addEventListener("focus", () => send("focusWindow"));
  el("vaultPinInput").addEventListener("keydown", (e) => {
    if (e.key === "Enter") el("btnVaultUnlock").click();
  });
  el("btnVaultUnlock").addEventListener("click", () => {
    const pin = el("vaultPinInput").value.trim();
    if (pin.length < 4) {
      showToast("PIN en az 4 karakter olmalı");
      return;
    }
    state._pendingVaultPin = pin;
    send("vaultUnlockOrSetup", { pin });
  });
  el("btnVaultSave").addEventListener("click", () => {
    if (!state.vaultUnlockedPin) return;
    send("vaultSaveSecret", {
      pin: state.vaultUnlockedPin,
      secretText: el("vaultSecretArea").value
    });
  });
  el("btnVaultLock").addEventListener("click", () => {
    lockVaultUi();
    showToast("🔒 Gizli kasa kilitlendi");
  });

  // --- DAILY PC SCREEN TIME & SMART AUTOMATIONS ---
  function renderScreenTime(data) {
    if (!data) return;
    state.screenTime = data;
    el("stTotalBadge").textContent = `Toplam: ${data.totalText || "0 dk"}`;
    const box = el("screenTimeList");
    box.innerHTML = "";
    const apps = data.topApps || [];
    if (apps.length === 0) {
      box.innerHTML = `<div class="empty-hint" style="padding:10px">Bugün için uygulama kullanım verisi toplanıyor...</div>`;
      return;
    }
    apps.forEach((a) => {
      const row = document.createElement("div");
      row.className = "st-bar-row";
      const head = document.createElement("div");
      head.className = "st-bar-head";
      if (a.iconBase64) {
        const img = document.createElement("img");
        img.className = "sr-icon";
        img.style.width = "16px";
        img.style.height = "16px";
        img.src = a.iconBase64;
        head.appendChild(img);
      }
      const nm = document.createElement("span");
      nm.textContent = a.appName;
      const tm = document.createElement("strong");
      tm.textContent = a.formattedTime;
      head.append(nm, tm);

      const bar = document.createElement("div");
      bar.className = "mini-bar";
      const fill = document.createElement("div");
      fill.className = "mini-fill";
      fill.style.width = `${a.percentOfTop || 10}%`;
      bar.appendChild(fill);

      row.append(head, bar);
      box.appendChild(row);
    });
  }

  el("btnRefreshScreenTime").addEventListener("click", () => send("getScreenTime"));

  ["chkAutoNightDim", "inpAutoNightTime", "selAutoNightBright", "selAutoLockIdle"].forEach((id) => {
    el(id).addEventListener("change", () => {
      state.settings.autoNightDimEnabled = el("chkAutoNightDim").checked;
      state.settings.autoNightTimeHHmm = el("inpAutoNightTime").value || "23:00";
      state.settings.autoNightBrightness = Number(el("selAutoNightBright").value) || 55;
      state.settings.autoLockIdleMinutes = Number(el("selAutoLockIdle").value) || 0;
      pushSettings();
      showToast("Otomasyon kuralı güncellendi");
    });
  });

  // Live Currency / Gram Altın / Crypto + Converter & Maintenance
  function updateFinanceConverter() {
    const amt = Math.max(0, Number(el("convAmount").value) || 0);
    const unit = el("convUnit").value;
    let rate = 0;
    if (unit === "USD") rate = state.rates.usdTry;
    else if (unit === "EUR") rate = state.rates.eurTry;
    else if (unit === "GOLD") rate = state.rates.goldGramTry;

    if (rate > 0) {
      const tl = amt * rate;
      el("convResult").textContent = `= ${tl.toLocaleString("tr-TR", { maximumFractionDigits: 2 })} ₺`;
    } else {
      el("convResult").textContent = "= -- ₺";
    }
  }

  async function refreshMarketRates() {
    try {
      const fxRes = await fetch("https://open.er-api.com/v6/latest/USD");
      if (fxRes.ok) {
        const fx = await fxRes.json();
        const tryRate = fx?.rates?.TRY || 0;
        const eurRate = fx?.rates?.EUR || 0;
        if (tryRate > 0) {
          state.rates.usdTry = tryRate;
          el("rateUsd").textContent = `${tryRate.toFixed(2)} ₺`;
          if (eurRate > 0) {
            state.rates.eurTry = tryRate / eurRate;
            el("rateEur").textContent = `${state.rates.eurTry.toFixed(2)} ₺`;
          }
        }
      }
    } catch {}

    try {
      const [btcRes, goldRes] = await Promise.all([
        fetch("https://api.binance.com/api/v3/ticker/24hr?symbol=BTCUSDT"),
        fetch("https://api.binance.com/api/v3/ticker/price?symbol=PAXGUSDT")
      ]);
      if (btcRes.ok) {
        const b = await btcRes.json();
        const btc = Number(b.lastPrice ?? b.price);
        if (btc > 0) {
          state.rates.btcUsd = btc;
          state.btcChange24h = Number(b.priceChangePercent);
          el("rateBtc").textContent = `$${Math.round(btc).toLocaleString("en-US")}`;
        }
      }
      if (goldRes.ok && state.rates.usdTry > 0) {
        const g = await goldRes.json();
        const ounceUsd = Number(g.price);
        if (ounceUsd > 0) {
          const gramTry = (ounceUsd / 31.1034768) * state.rates.usdTry;
          state.rates.goldGramTry = gramTry;
          el("rateGold").textContent = `${Math.round(gramTry).toLocaleString("tr-TR")} ₺`;
        }
      }
    } catch {}

    updateFinanceConverter();
    renderMarketWidget();
    refreshUsdSparkline();
  }

  el("convAmount").addEventListener("focus", () => send("focusWindow"));
  el("convAmount").addEventListener("input", updateFinanceConverter);
  el("convUnit").addEventListener("change", updateFinanceConverter);
  el("btnRefreshRates").addEventListener("click", () => {
    refreshMarketRates();
    showToast("Piyasa verileri güncellendi");
  });
  setInterval(refreshMarketRates, 10 * 60 * 1000);

  el("btnRunNetDiag").addEventListener("click", () => send("runNetDiag"));
  el("btnOptimizeRam").addEventListener("click", () => send("optimizeRam"));
  el("btnFlushDns").addEventListener("click", () => send("flushDns"));
  el("chipCopyIp").addEventListener("click", () => {
    const ip = el("diagIp").textContent;
    if (ip && ip !== "--" && ip !== "-") {
      send("copyText", { text: ip });
      showToast(`IP kopyalandı: ${ip}`);
    }
  });

  // Screen Color Picker
  function renderPalette() {
    const grid = el("colorPaletteGrid");
    grid.innerHTML = "";
    state.pickedColors.forEach((hex) => {
      const chip = document.createElement("div");
      chip.className = "swatch-chip";
      chip.style.background = hex;
      chip.title = `${hex} (Kopyala)`;
      chip.addEventListener("click", () => {
        el("lastColorSwatch").style.background = hex;
        el("lastColorHex").textContent = hex;
        send("copyText", { text: hex });
        showToast(`${hex} kopyalandı`);
      });
      grid.appendChild(chip);
    });
  }

  el("btnPickColor").addEventListener("click", () => send("pickScreenColor"));

  // Quick Camera Mirror
  async function toggleMirror() {
    if (state.mirrorStream) {
      stopMirror();
      return;
    }
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ video: { width: 640, height: 360 }, audio: false });
      state.mirrorStream = stream;
      const vid = el("mirrorVideo");
      vid.srcObject = stream;
      vid.classList.remove("hidden");
      el("mirrorPlaceholder").classList.add("hidden");
      el("btnToggleMirror").textContent = "⏹ Aynayı Kapat";
    } catch {
      showToast("Kamera bulunamadı veya erişilemedi");
    }
  }

  function stopMirror() {
    if (state.mirrorStream) {
      state.mirrorStream.getTracks().forEach((t) => t.stop());
      state.mirrorStream = null;
    }
    el("mirrorVideo").srcObject = null;
    el("mirrorVideo").classList.add("hidden");
    el("mirrorPlaceholder").classList.remove("hidden");
    el("btnToggleMirror").textContent = "📷 Aynayı Aç";
  }

  el("btnToggleMirror").addEventListener("click", toggleMirror);

  // --- TAB 6: SETTINGS ---
  function hexToRgbTuple(hex) {
    const clean = hex.replace("#", "");
    const num = parseInt(clean, 16);
    return `${(num >> 16) & 255}, ${(num >> 8) & 255}, ${num & 255}`;
  }

  function formatHorizOffsetLabel(off) {
    const v = Math.round(Number(off) || 0);
    if (Math.abs(v) <= 1) return "Orta";
    return v < 0 ? `Sol %${Math.abs(v)}` : `Sağ %${v}`;
  }

  function getActiveNotchTargetWidth() {
    if (state.alarmModalOpen) return 520;
    if ((state.winNotifPopupOpen || state.songPopupOpen || state.btPopupOpen) && !state.expanded) return 458;
    if (state.expanded) {
      if (state.activeTab === "gemini") return getClampedGeminiSize().w;
      return 768;
    }
    const sz = state.settings.compactSize || "medium";
    return sz === "small" ? 372 : sz === "large" ? 456 : 412;
  }

  function applyHorizShiftCss(off) {
    const clamped = Math.max(-100, Math.min(100, Number(off) || 0));
    const norm = clamped / 100;
    const stageW = Math.max(800, window.innerWidth || 1440);
    const notchW = getActiveNotchTargetWidth();
    const maxShiftPx = Math.max(0, (stageW - notchW) / 2 - 14);
    const shiftPx = Math.round(norm * maxShiftPx);

    document.documentElement.style.setProperty("--notch-shift-x", `${shiftPx}px`);

    const thumb = el("horizCustomThumb");
    const lbl = el("horizOffsetLabel");
    if (thumb) thumb.style.left = `${((clamped + 100) / 200) * 100}%`;
    if (lbl) lbl.textContent = formatHorizOffsetLabel(clamped);
    reportBounds();
  }

  window.addEventListener("resize", () => applyHorizShiftCss(state.settings.horizontalOffset || 0));

  // Header Drag-to-Move Horizontal Handle (↔) — uses physical e.screenX (zero feedback oscillation!)
  (() => {
    const moveBtn = el("btnMoveHoriz");
    let moving = false;
    let startScreenX = 0;
    let startOff = 0;

    moveBtn.addEventListener("pointerdown", (e) => {
      if (e.button !== 0) return;
      e.preventDefault();
      moving = true;
      startScreenX = e.screenX;
      startOff = Number(state.settings.horizontalOffset) || 0;
      moveBtn.setPointerCapture(e.pointerId);
      moveBtn.classList.add("active");
      shell.classList.add("resizing");
      send("setGeminiResizing", { resizing: true });
    });

    moveBtn.addEventListener("pointermove", (e) => {
      if (!moving) return;
      const dx = e.screenX - startScreenX;
      const maxShift = Math.max(200, ((window.innerWidth || 1440) - getActiveNotchTargetWidth()) / 2 - 14);
      const next = Math.round(Math.max(-100, Math.min(100, startOff + (dx / maxShift) * 100)));
      if (next !== state.settings.horizontalOffset) {
        state.settings.horizontalOffset = next;
        applyHorizShiftCss(next);
        if (state.activeTab === "gemini") syncGeminiWebNow();
      }
    });

    function endMove(e) {
      if (!moving) return;
      moving = false;
      try { moveBtn.releasePointerCapture(e.pointerId); } catch {}
      moveBtn.classList.remove("active");
      shell.classList.remove("resizing");
      send("setGeminiResizing", { resizing: false });
      send("setHorizontalOffset", { offset: Number(state.settings.horizontalOffset) || 0, save: true });
      reportBounds();
      if (state.activeTab === "gemini") syncGeminiWebNow();
    }

    moveBtn.addEventListener("pointerup", endMove);
    moveBtn.addEventListener("pointercancel", endMove);
    moveBtn.addEventListener("dblclick", () => {
      state.settings.horizontalOffset = 0;
      applyHorizShiftCss(0);
      send("setHorizontalOffset", { offset: 0, save: true });
      if (state.activeTab === "gemini") syncGeminiWebNow();
      showToast("Çentik ekranın tam ortasına hizalandı");
    });
  })();

  function applySettingsToUi(s) {
    const prevCity = state.settings.weatherCity;
    const prevLat = state.settings.weatherLat;
    state.settings = { ...state.settings, ...s };

    applyHorizShiftCss(state.settings.horizontalOffset || 0);
    document.documentElement.style.setProperty("--notch-opacity", String(state.settings.opacity || 0.96));
    document.body.dataset.font = state.settings.fontStyle || "neotech";
    document.body.dataset.skin = state.settings.notchSkin || "obsidian";

    shell.classList.remove("size-small", "size-medium", "size-large");
    shell.classList.add(`size-${state.settings.compactSize || "medium"}`);
    shell.classList.toggle("ambient-on", !!state.settings.ambientGlow);

    if (state.settings.accentColor && state.settings.accentColor !== "auto") {
      const rgb = hexToRgbTuple(state.settings.accentColor);
      document.documentElement.style.setProperty("--accent", state.settings.accentColor);
      document.documentElement.style.setProperty("--accent-rgb", rgb);
      document.documentElement.style.setProperty("--ambient-rgb", rgb);
    }

    if (el("chkAutoNightDim")) el("chkAutoNightDim").checked = !!state.settings.autoNightDimEnabled;
    if (el("inpAutoNightTime")) el("inpAutoNightTime").value = state.settings.autoNightTimeHHmm || "23:00";
    if (el("selAutoNightBright")) el("selAutoNightBright").value = String(state.settings.autoNightBrightness || 55);
    if (el("selAutoLockIdle")) el("selAutoLockIdle").value = String(state.settings.autoLockIdleMinutes || 0);

    // Live Toggle Module Visibility across Tabs!
    el("btnToggleBtHub")?.classList.toggle("hidden", state.settings.enableBluetoothCapsule === false);
    el("pipNoteActionsWrap")?.classList.toggle("hidden", state.settings.enableFloatingPip === false);
    el("btnNotifCenter")?.classList.toggle("hidden", state.settings.enableWinNotifications === false);
    el("profilesStripWrap")?.classList.toggle("hidden", state.settings.enableProfiles === false);
    el("subtoolBtnConverter")?.classList.toggle("hidden", state.settings.enableImageConverter === false);
    el("btnQrModeWifi")?.classList.toggle("hidden", state.settings.enableWifiDrop === false);
    el("subtoolBtnAmbient")?.classList.toggle("hidden", state.settings.enableAmbientMixer === false);
    el("subtoolBtnVault")?.classList.toggle("hidden", state.settings.enableVaultSnippets === false);
    el("subtoolBtnScreentime")?.classList.toggle("hidden", state.settings.enableScreenTime === false);
    el("btnScreenVideoRec")?.classList.toggle("hidden", state.settings.enableScreenRecorder === false);
    el("btnQaScreenRec")?.classList.toggle("hidden", state.settings.enableScreenRecorder === false);
    if (state.settings.enableRealSpectrum === false) {
      applyLiveSpectrum({ left: 0, right: 0, peak: 0 });
    }
    el("tileCpuHunter").style.cursor = state.settings.enableProcessHunter === false ? "default" : "pointer";
    if (state.settings.enableLiveLyrics === false) {
      el("liveLyricLine")?.classList.add("hidden");
      el("btnToggleLyricsSheet")?.classList.add("hidden");
    }

    if ((prevCity && prevCity !== state.settings.weatherCity) || (prevLat && prevLat !== state.settings.weatherLat)) {
      refreshWeather();
    }

    renderShelf(state.shelfFiles);
    renderClipboard(state.clipboard);
    renderSnippets();
    applyGeminiModeUi();
    syncOverviewWidgets();
    updateClockAndCompact();
    if (state.expanded && state.activeTab === "overview") {
      syncExpandedHeight();
    }
    trackTransitionBounds(400);
  }

  // --- MODULAR IN-NOTCH OVERVIEW WIDGETS ENGINE ---
  const WIDGET_SETTING_KEYS = {
    control: "widgetControl",
    market: "widgetMarket",
    forecast: "widgetForecast",
    quickai: "widgetQuickAi",
    agenda: "widgetAgenda",
    news: "widgetNews",
    sports: "widgetSports",
    wellness: "widgetWellness"
  };

  function syncOverviewWidgets() {
    const deck = el("notchWidgetDeck");
    if (!deck) return;

    const defaultOrder = ["control", "market", "forecast", "quickai", "agenda", "news", "sports", "wellness"];
    const order = Array.isArray(state.settings.widgetOrder) && state.settings.widgetOrder.length > 0
      ? [...state.settings.widgetOrder]
      : defaultOrder;
    defaultOrder.forEach((id) => { if (!order.includes(id)) order.push(id); });

    const visibleCards = [];
    order.forEach((wid) => {
      const card = el(`nwCard-${wid}`);
      if (!card) return;
      deck.appendChild(card);
      const prop = WIDGET_SETTING_KEYS[wid];
      const enabled = !!state.settings[prop];
      card.classList.toggle("hidden", !enabled);
      card.classList.remove("nw-span-full");
      if (enabled) visibleCards.push(card);
    });

    deck.classList.toggle("hidden", visibleCards.length === 0);
    el("nwFooterBar")?.classList.toggle("hidden", visibleCards.length === 0);
    // Always keep strict 2-column Bento pairing (like System + Weather row) without stretching odd cards across full width!

    const cat = state.settings.widgetNewsCategory || "tech";
    document.querySelectorAll(".nw-news-cat").forEach((b) => {
      b.classList.toggle("active", b.dataset.cat === cat);
    });
    const team = state.settings.widgetSportsTeam || "Tümü";
    if (el("nwSportsTeamBadge")) {
      el("nwSportsTeamBadge").textContent = (!team || team === "Tümü") ? "Süper Lig" : team;
    }

    renderMarketWidget();
    renderForecastWidget();
    renderAgendaWidget();
    renderWellnessWidget();

    if (state.settings.widgetNews && Date.now() - state.widgetNewsLoadedAt > 120000) {
      state.widgetNewsLoadedAt = Date.now();
      send("fetchWidgetNews", { category: cat });
    }
    if (state.settings.widgetSports && Date.now() - state.widgetSportsLoadedAt > 90000) {
      state.widgetSportsLoadedAt = Date.now();
      send("fetchWidgetSports", { team });
    }
  }

  function renderMarketWidget() {
    if (!el("nwRateUsd")) return;
    const r = state.rates;
    el("nwRateUsd").textContent = r.usdTry > 0 ? `${r.usdTry.toFixed(2)} ₺` : "-- ₺";
    el("nwRateEur").textContent = r.eurTry > 0 ? `${r.eurTry.toFixed(2)} ₺` : "-- ₺";
    el("nwRateGold").textContent = r.goldGramTry > 0 ? `${Math.round(r.goldGramTry).toLocaleString("tr-TR")} ₺` : "-- ₺";
    el("nwRateBtc").textContent = r.btcUsd > 0 ? `$${Math.round(r.btcUsd).toLocaleString("en-US")}` : "$--";
    const chgEl = el("nwBtcChg");
    if (chgEl && Number.isFinite(state.btcChange24h)) {
      const v = state.btcChange24h;
      chgEl.textContent = `${v >= 0 ? "+" : ""}${v.toFixed(1)}%`;
      chgEl.className = "mk-chg " + (v >= 0 ? "up" : "down");
    }
  }

  async function refreshUsdSparkline() {
    try {
      const end = new Date();
      const start = new Date(Date.now() - 10 * 86400000);
      const fmt = (d) => d.toISOString().slice(0, 10);
      const res = await fetch(`https://api.frankfurter.app/${fmt(start)}..${fmt(end)}?from=USD&to=TRY`);
      if (!res.ok) return;
      const data = await res.json();
      const pts = Object.values(data.rates || {}).map((x) => Number(x.TRY)).filter((v) => v > 0);
      if (pts.length >= 2 && el("nwMktSparkPath")) {
        const min = Math.min(...pts);
        const max = Math.max(...pts);
        const span = Math.max(0.0001, max - min);
        const coords = pts.map((v, idx) => {
          const x = ((idx / (pts.length - 1)) * 180).toFixed(1);
          const y = (20 - ((v - min) / span) * 15.5).toFixed(1);
          return { x, y };
        });
        const lineD = coords.map((c, idx) => `${idx === 0 ? "M" : "L"}${c.x},${c.y}`).join(" ");
        el("nwMktSparkPath").setAttribute("d", lineD);
        if (el("nwMktSparkArea")) {
          el("nwMktSparkArea").setAttribute("d", `M0,24 ${coords.map((c) => `L${c.x},${c.y}`).join(" ")} L180,24 Z`);
        }
      }
    } catch {}
  }

  function renderForecastWidget() {
    const box = el("nwForecastRow");
    if (!box) return;
    if (!state.forecastDays || state.forecastDays.length === 0) return;
    box.innerHTML = "";
    state.forecastDays.forEach((d) => {
      const cell = document.createElement("div");
      cell.className = "nw-fc-day";
      cell.innerHTML = `
        <div class="nw-fc-name">${d.lbl}</div>
        <div class="nw-fc-ico">${d.ico}</div>
        <div class="nw-fc-temp">${d.tMax}° <span>${d.tMin}°</span></div>
        <div class="nw-fc-rain-wrap">
          <div class="nw-fc-rbar"><i style="width:${Math.min(100, Math.max(6, d.rain))}%"></i></div>
          <div class="nw-fc-rain">%${d.rain}</div>
        </div>
      `;
      box.appendChild(cell);
    });
  }

  function renderAgendaWidget() {
    const box = el("nwAgendaList");
    if (!box) return;
    box.innerHTML = "";

    const todayIso = getTodayIso();
    const todayEvents = (state.calendarEvents || []).filter((e) => e.dateIso === todayIso);
    const pendingCount = (state.todos || []).filter((t) => !t.done).length + todayEvents.length;
    if (el("nwAgendaCount")) el("nwAgendaCount").textContent = `${pendingCount} Aktif`;

    todayEvents.slice(0, 2).forEach((ev) => {
      const row = document.createElement("div");
      row.className = "nw-todo-row";
      row.innerHTML = `<span class="nw-ev-dot"></span><span class="nw-todo-txt">[${ev.timeHHmm}] ${ev.title}</span>`;
      row.addEventListener("click", () => switchTab("calendar"));
      box.appendChild(row);
    });

    (state.todos || []).slice(0, 4).forEach((t) => {
      const row = document.createElement("div");
      row.className = "nw-todo-row" + (t.done ? " done" : "");
      const pill = document.createElement("span");
      pill.className = "nw-chk-pill";
      pill.innerHTML = `<svg viewBox="0 0 24 24"><polyline points="20 6 9 17 4 12"/></svg>`;
      const sp = document.createElement("span");
      sp.className = "nw-todo-txt";
      sp.textContent = t.text;
      row.addEventListener("click", () => {
        t.done = !t.done;
        send("saveTodos", { todos: state.todos });
        renderTodos();
      });
      row.append(pill, sp);
      box.appendChild(row);
    });

    if (todayEvents.length === 0 && (!state.todos || state.todos.length === 0)) {
      box.innerHTML = `<div class="nw-empty">Bugün için kayıtlı görev veya alarm yok.</div>`;
    }
  }

  function renderNewsWidget(items) {
    const box = el("nwNewsList");
    if (!box) return;
    if (!Array.isArray(items) || items.length === 0) {
      box.innerHTML = `<div class="nw-empty">Haber kaynağına şu an ulaşılamadı.</div>`;
      return;
    }
    box.innerHTML = "";
    items.slice(0, 3).forEach((it) => {
      const row = document.createElement("div");
      row.className = "nw-news-row";
      row.title = `${it.source}: ${it.title}`;
      row.innerHTML = `
        <span class="nw-news-dot"></span>
        <span class="nw-news-ttl">${it.title}</span>
        <span class="nw-news-meta">${it.timeText || it.source}</span>
      `;
      row.addEventListener("click", () => {
        if (it.url) send("launchPath", { path: it.url });
      });
      box.appendChild(row);
    });
  }

  function renderSportsWidget(matches) {
    const box = el("nwSportsList");
    if (!box) return;
    if (!Array.isArray(matches) || matches.length === 0) {
      box.innerHTML = `<div class="nw-empty">Yakın tarihli aktif maç bulunamadı.</div>`;
      return;
    }
    box.innerHTML = "";
    matches.slice(0, 3).forEach((m) => {
      const row = document.createElement("div");
      row.className = "nw-match-row" + (m.isFavorite ? " fav" : "");
      row.title = m.league;
      row.innerHTML = `
        <span class="nw-m-teams">${m.homeTeam} - ${m.awayTeam}</span>
        <span class="nw-m-score">${m.scoreText}</span>
        <span class="nw-m-stat ${m.isLive ? "live" : ""}">${m.isLive ? "● " : ""}${m.statusText}</span>
      `;
      box.appendChild(row);
    });
  }

  function renderWellnessWidget() {
    const goal = Math.max(4, Number(state.settings.widgetWaterGoal) || 8);
    const cur = Math.max(0, Number(state.waterCountToday) || 0);
    if (el("nwWaterText")) el("nwWaterText").textContent = `${cur} / ${goal} Bardak`;
    const drops = el("nwWaterDrops");
    if (drops) {
      drops.innerHTML = "";
      const totalPills = Math.min(14, Math.max(goal, cur));
      for (let i = 0; i < totalPills; i++) {
        const d = document.createElement("span");
        d.className = "nw-drop" + (i < cur ? " filled" : "");
        drops.appendChild(d);
      }
    }
  }

  setInterval(() => {
    if (!state.settings.widgetWellness || state.eyeTimerPaused) return;
    state.eyeRemainSec = Math.max(0, state.eyeRemainSec - 1);
    const mm = String(Math.floor(state.eyeRemainSec / 60)).padStart(2, "0");
    const ss = String(state.eyeRemainSec % 60).padStart(2, "0");
    if (el("nwEyeTimer")) el("nwEyeTimer").textContent = `${mm}:${ss}`;
    if (el("nwEyeRingBar")) {
      const pct = state.eyeRemainSec / (20 * 60);
      el("nwEyeRingBar").style.strokeDashoffset = (113.1 * (1 - pct)).toFixed(1);
    }
    if (state.eyeRemainSec === 0) {
      state.eyeRemainSec = 20 * 60;
      showCompactAlertBanner("eye", "20 sn Göz Molası: 6m Uzağa Bakın", "20-20-20");
      showToast("Göz Dinlendirme Zamanı: 20 saniye uzağa bakın");
    }
  }, 1000);

  document.querySelectorAll("[data-open-widgets]").forEach((b) => {
    b.addEventListener("click", () => send("openSettingsWindow", { section: "widgets" }));
  });
  el("btnManageWidgetsInline")?.addEventListener("click", () => send("openSettingsWindow", { section: "widgets" }));

  el("nwBtnWifi")?.addEventListener("click", () => send("launchPath", { path: "ms-settings:network-wifi" }));
  el("nwBtnBt")?.addEventListener("click", () => send("btToggleRadio", { turnOn: !state.btRadioOn }));
  el("nwBtnCaf")?.addEventListener("click", () => send("quickAction", { action: "caffeine" }));
  el("nwBtnSnip")?.addEventListener("click", () => send("quickAction", { action: "snip" }));
  el("nwBtnOcr")?.addEventListener("click", () => send("runScreenOcr"));
  el("nwBtnRam")?.addEventListener("click", () => send("optimizeRam"));

  el("nwBtnRefreshMarket")?.addEventListener("click", () => {
    refreshMarketRates();
    showToast("Piyasa verileri güncellendi");
  });
  document.querySelectorAll("[data-copy-rate]").forEach((pill) => {
    pill.addEventListener("click", () => {
      const k = pill.dataset.copyRate;
      const valMap = {
        usd: el("nwRateUsd")?.textContent,
        eur: el("nwRateEur")?.textContent,
        gold: el("nwRateGold")?.textContent,
        btc: el("nwRateBtc")?.textContent
      };
      const txt = valMap[k] || "";
      if (txt && !txt.includes("--")) {
        send("copyText", { text: txt });
        showToast(`${txt} kopyalandı`);
      }
    });
  });

  function setQuickAiMode(mode) {
    state.quickAiMode = mode;
    el("nwModeTr")?.classList.toggle("active", mode === "translate");
    el("nwModeAi")?.classList.toggle("active", mode === "ai");
    if (el("nwQuickAiInp")) {
      el("nwQuickAiInp").placeholder = mode === "translate"
        ? "Çevrilecek metni yazın (TR ↔ EN)..."
        : "Gemini'ye tek satır soru sorun...";
    }
  }
  el("nwModeTr")?.addEventListener("click", () => setQuickAiMode("translate"));
  el("nwModeAi")?.addEventListener("click", () => setQuickAiMode("ai"));

  function runQuickAiOrTranslate() {
    const inp = el("nwQuickAiInp");
    const txt = (inp?.value || "").trim();
    if (!txt) return;
    if (el("nwQuickAiOut")) el("nwQuickAiOut").innerHTML = `<span class="nw-muted">İşleniyor...</span>`;
    if (state.quickAiMode === "translate") {
      send("widgetQuickTranslate", { text: txt });
    } else {
      send("widgetQuickAiAsk", { text: txt });
    }
  }
  el("nwQuickAiInp")?.addEventListener("focus", () => send("focusWindow"));
  el("nwQuickAiInp")?.addEventListener("keydown", (e) => {
    if (e.key === "Enter") runQuickAiOrTranslate();
  });
  el("nwQuickAiBtn")?.addEventListener("click", runQuickAiOrTranslate);
  el("nwQuickAiOut")?.addEventListener("click", () => {
    if (state.lastQuickAiAnswer) {
      send("copyText", { text: state.lastQuickAiAnswer });
      showToast("Yanıt panoya kopyalandı");
    }
  });

  function addQuickAgendaTodo() {
    const inp = el("nwTodoInp");
    const txt = (inp?.value || "").trim();
    if (!txt) return;
    state.todos.unshift({
      id: Math.random().toString(36).slice(2, 11),
      text: txt,
      done: false
    });
    inp.value = "";
    send("saveTodos", { todos: state.todos });
    renderTodos();
  }
  el("nwTodoInp")?.addEventListener("focus", () => send("focusWindow"));
  el("nwTodoInp")?.addEventListener("keydown", (e) => {
    if (e.key === "Enter") addQuickAgendaTodo();
  });
  el("nwTodoAddBtn")?.addEventListener("click", addQuickAgendaTodo);

  document.querySelectorAll(".nw-news-cat").forEach((btn) => {
    btn.addEventListener("click", () => {
      const cat = btn.dataset.cat || "tech";
      state.settings.widgetNewsCategory = cat;
      document.querySelectorAll(".nw-news-cat").forEach((b) => b.classList.toggle("active", b === btn));
      if (el("nwNewsList")) el("nwNewsList").innerHTML = `<div class="nw-empty">Başlıklar yükleniyor...</div>`;
      pushSettings();
      send("fetchWidgetNews", { category: cat });
    });
  });

  el("nwBtnRefreshSports")?.addEventListener("click", () => {
    if (el("nwSportsList")) el("nwSportsList").innerHTML = `<div class="nw-empty">Skorlar yenileniyor...</div>`;
    send("fetchWidgetSports", { team: state.settings.widgetSportsTeam || "Tümü" });
  });

  el("nwBtnAddWater")?.addEventListener("click", () => {
    state.waterCountToday = (Number(state.waterCountToday) || 0) + 1;
    renderWellnessWidget();
    send("updateWaterCount", { count: state.waterCountToday });
    const goal = Number(state.settings.widgetWaterGoal) || 8;
    if (state.waterCountToday === goal) {
      showToast("🎉 Günlük su hedefini tamamladınız!");
    }
  });
  el("nwBtnResetWater")?.addEventListener("click", () => {
    state.waterCountToday = 0;
    renderWellnessWidget();
    send("updateWaterCount", { count: 0 });
  });
  el("nwEyeToggleBox")?.addEventListener("click", () => {
    state.eyeRemainSec = 20 * 60;
    if (el("nwEyeTimer")) el("nwEyeTimer").textContent = "20:00";
    showToast("👁️ 20 dakikalık göz sağlığı sayacı yenilendi");
  });

  function pushSettings() {
    send("updateSettings", { settings: state.settings });
  }

  // --- INCOMING MESSAGES FROM C# BACKEND ---
  window.chrome?.webview?.addEventListener("message", (ev) => {
    const msg = ev.data;
    if (!msg || !msg.type) return;
    const p = msg.payload;

    switch (msg.type) {
      case "init": {
        const cfg = p.config || {};
        renderDock(cfg.dockApps || []);
        renderShelf(cfg.shelfFiles || []);
        renderClipboard(cfg.clipboardHistory || []);
        el("quickNotesArea").value = cfg.quickNotes || "";
        state.todos = cfg.todos || [];
        state.reminders = cfg.reminders || [];
        state.calendarEvents = cfg.calendarEvents || [];
        state.quickSnippets = cfg.quickSnippets || [];
        state.waterCountToday = cfg.waterCountToday || 0;
        state.vaultHasPin = !!p.vaultHasPin;
        renderTodos();
        renderCalendar();
        renderSnippets();
        syncVaultLockHint();
        updateMicStatusUi(p.micStatus);
        renderScreenTime(p.screenTime);
        renderVoiceNotes(p.voiceNotes || []);
        renderWinNotifHistory(p.winNotifications || []);
        if (cfg.pickedColors?.length) state.pickedColors = cfg.pickedColors;
        renderPalette();

        applySettingsToUi(cfg.settings || {});

        renderSearchResults(p.initialSearch || []);
        el("btnPin").classList.toggle("active", !!p.pinned);
        refreshWeather();
        reportBounds();
        break;
      }

      case "stateChange":
        setExpanded(!!p.expanded);
        el("btnPin").classList.toggle("active", !!p.pinned);
        break;

      case "switchTab":
        if (p?.tab) switchTab(p.tab);
        break;

      case "dragState": {
        const ov = el("dragOverlay");
        if (!p?.active) {
          ov.classList.add("hidden");
          break;
        }
        ov.classList.remove("hidden");
        const zApps = el("dragZoneApps");
        const zShelf = el("dragZoneShelf");
        if (p.splitMode) {
          zApps.classList.remove("hidden");
          zShelf.classList.remove("hidden");
          zApps.classList.toggle("active", p.zone === "apps");
          zShelf.classList.toggle("active", p.zone === "shelf");
        } else if (p.zone === "apps") {
          zApps.classList.remove("hidden");
          zApps.classList.add("active");
          zShelf.classList.add("hidden");
        } else {
          zShelf.classList.remove("hidden");
          zShelf.classList.add("active");
          zApps.classList.add("hidden");
        }
        break;
      }

      case "openSearchHotkey":
        setExpanded(true);
        switchTab("search");
        el("searchInput").select();
        break;

      case "openGeminiHotkey":
        setExpanded(true);
        switchTab("gemini");
        break;

      case "openVaultHotkey":
        setExpanded(true);
        switchTab("tools");
        el("subtoolBtnVault")?.click();
        setTimeout(() => el("vaultPinInput")?.focus(), 60);
        break;

      case "hotkeyToggleScreenRec":
        toggleScreenVideoRecording();
        break;

      case "quickNotesSynced":
        if (typeof p?.text === "string" && document.activeElement !== el("quickNotesArea")) {
          el("quickNotesArea").value = p.text;
        }
        break;

      case "btStatus":
        renderBtHubStatus(p);
        break;

      case "btDeviceConnectionEvent":
        if (p?.device) {
          showBtIslandCapsule(p.device, !!p.connected);
        }
        break;

      case "hotkeysUpdated":
        if (Array.isArray(p?.hotkeys)) {
          state.settings.hotkeys = p.hotkeys;
        }
        if (p?.message) showToast(p.message);
        break;

      case "geminiScreenCaptured":
        if (p?.jpegBase64) {
          state.pendingGemImageB64 = p.jpegBase64;
          el("gemScreenThumb").src = `data:image/jpeg;base64,${p.jpegBase64}`;
          el("geminiAttachBar").classList.remove("hidden");
          send("focusWindow");
          el("gemPromptInput").focus();
          showToast("Ekran görüntüsü eklendi");
        }
        break;

      case "geminiClipboardText":
        if (state._qrWantsClipboard) {
          state._qrWantsClipboard = false;
          if (p?.text) {
            el("qrTextInput").value = p.text;
            updateQrImage(p.text);
            showToast("Pano metninden QR üretildi");
          } else {
            showToast("Panoda metin bulunamadı");
          }
          break;
        }
        if (p?.text) {
          const inp = el("gemPromptInput");
          inp.value = inp.value ? `${inp.value}\n${p.text}` : `Şu metni incele / özetle: "${p.text}"`;
          send("focusWindow");
          inp.focus();
          showToast("Pano metni eklendi");
        } else {
          showToast("Panoda metin bulunamadı");
        }
        break;

      case "geminiApiReply":
        state.gemBusy = false;
        if (thinkingBubble) {
          thinkingBubble.remove();
          thinkingBubble = null;
        }
        appendGeminiBubble("model", p?.reply || "Yanıt alınamadı.", !p?.ok);
        break;

      case "pinChanged":
        state.pinned = !!p.pinned;
        el("btnPin").classList.toggle("active", state.pinned);
        showToast(state.pinned ? "Çentik açık sabitlendi" : "Sabitleme kaldırıldı");
        break;

      case "telemetry":
        if (p.stats) renderStats(p.stats);
        if (p.media) renderMedia(p.media);
        if (typeof p.indexedCount === "number") {
          el("indexBadge").textContent = `${p.indexedCount} öğe`;
        }
        if (typeof p.voiceRecording === "boolean") {
          state.voiceRecording = p.voiceRecording;
          state.voiceElapsedSec = p.voiceElapsedSec || 0;
          syncCompactRecBadge();
          if (p.voiceRecording) {
            const txt = formatTime(state.voiceElapsedSec);
            el("btnVoiceRec").textContent = `■ Bitir (${txt})`;
          } else {
            el("btnVoiceRec").textContent = "● Ses + Yazı";
          }
        }
        updateClockAndCompact();
        break;

      case "audioSpectrum":
        applyLiveSpectrum(p || {});
        break;

      case "micStatus":
        updateMicStatusUi(p);
        break;

      case "wifiShareState":
        state.wifiShareActive = !!p?.active;
        state.wifiShareUrl = p?.url || "";
        el("btnWifiStop").classList.toggle("hidden", !state.wifiShareActive);
        if (state.wifiShareActive && state.wifiShareUrl) {
          if (state.qrMode === "wifi") updateQrImage(state.wifiShareUrl);
          el("wifiShareStatusText").innerHTML = p.sharedFileName
            ? `<b>📤 Paylaşılan:</b> ${p.sharedFileName}<br/><span style="color:#a7f3d0">QR'ı telefon kamerasıyla okutarak indirin veya telefondan dosya gönderin.</span><br/><small>${state.wifiShareUrl}</small>`
            : `<b style="color:#a7f3d0">📥 Telefon Bağlantısı Hazır!</b><br/>QR kodu okutarak telefonunuzdan bilgisayara fotoğraf/dosya gönderebilirsiniz.<br/><small>${state.wifiShareUrl}</small>`;
        } else {
          if (state.qrMode === "wifi") updateQrImage("");
          el("wifiShareStatusText").textContent = "Paylaşım durduruldu. Yeni dosya seçebilir veya alıcıyı başlatabilirsiniz.";
        }
        break;

      case "phoneFileReceived":
        showToast(`📱 Telefondan alındı: ${p?.fileName || ""}`);
        break;

      case "vaultResult":
        if (p?.ok) {
          state.vaultHasPin = true;
          state.vaultUnlockedPin = state._pendingVaultPin || "";
          state._pendingVaultPin = "";
          el("vaultPinInput").value = "";
          el("vaultSecretArea").value = p.secretText || "";
          el("vaultLockBox").classList.add("hidden");
          el("vaultOpenBox").classList.remove("hidden");
          el("btnVaultLock").classList.remove("hidden");
          showToast(p.isNew ? "🔓 Gizli Kasa PIN kodu oluşturuldu" : "🔓 Gizli Kasa açıldı");
        } else {
          state._pendingVaultPin = "";
          showToast(p?.error || "PIN doğrulanamadı");
        }
        break;

      case "vaultSaved":
        showToast("🔒 Kasa AES-256 ile şifrelenip kaydedildi");
        break;

      case "screenTimeSummary":
        renderScreenTime(p);
        break;

      case "screenVideoSaved":
        showToast(`🎥 Video kaydedildi: ${p?.fileName} (${p?.sizeMb} MB)`);
        break;

      case "capsuleAlert":
        showCapsuleAlert(p || {});
        break;

      case "reminderTriggered":
        playChime();
        showCapsuleAlert({
          kind: "alarm",
          title: `${p?.time || ""} • ${p?.text || "Hatırlatıcı"}`,
          subtitle: "Alarm"
        });
        showToast(`⏰ Hatırlatıcı: ${p?.text || ""}`);
        break;

      case "calendarEventsUpdated":
        state.calendarEvents = p || [];
        renderCalendar();
        break;

      case "calendarAlarmTriggered":
        if (p) showCalendarAlarmModal(p);
        break;

      case "audioSessions":
        renderAppAudioSessions(p || []);
        break;

      case "winNotificationCaptured":
        if (p?.history) renderWinNotifHistory(p.history);
        if (p?.notification) showWinNotifIsland(p.notification);
        break;

      case "winNotificationsHistory":
        renderWinNotifHistory(p || []);
        break;

      case "heavyProcessesList":
        renderHeavyProcesses(p || []);
        break;

      case "convertImageLoaded":
        state.convSource = p;
        el("convPreviewImg").src = p.dataUrl;
        el("convPreviewImg").classList.remove("hidden");
        el("convPlaceholder").classList.add("hidden");
        el("convFileNameLbl").textContent = `${p.fileName} (${p.sizeKb} KB)`;
        el("btnRevealConverted").classList.add("hidden");
        break;

      case "imageConvertedSaved":
        state.lastConvertedOutPath = p?.outPath || "";
        el("btnRevealConverted").classList.remove("hidden");
        showToast(`Kaydedildi: ${p?.outName} (${p?.sizeKb} KB)`);
        break;

      case "ocrCompleted":
        setExpanded(true);
        switchTab("tools");
        document.querySelector('[data-tool="color"]')?.click();
        if (p?.ok && p.text) {
          el("ocrResultArea").value = p.text;
          showToast("Yazı okundu ve panoya kopyalandı!");
        } else {
          showToast("Seçilen alanda okunabilir yazı bulunamadı");
        }
        break;

      case "voiceState":
        state.voiceRecording = !!p?.recording;
        if (typeof p?.micHasDevice === "boolean") {
          updateMicStatusUi({ hasMic: p.micHasDevice, deviceName: p.micName || "" });
        }
        if (!state.voiceRecording) {
          stopBrowserSpeechToText();
        }
        renderVoiceNotes(p?.notes || []);
        el("btnVoiceRec").textContent = state.voiceRecording ? "■ Bitir" : "● Ses + Yazı";
        syncCompactRecBadge();
        if (p?.savedPath) showToast("🎙️ Ses (.wav) ve konuşma metni kaydedildi");
        else if (p?.error) showToast(p.error);
        break;

      case "ramOptimized":
        showToast(`RAM rahatlatıldı (~${p?.freedMb || 0} MB serbest)`);
        break;

      case "netDiagResult": {
        const ms = p?.pingMs >= 0 ? `${p.pingMs} ms` : "Zaman aşımı";
        el("diagPing").textContent = ms;
        el("diagIp").textContent = p?.localIp || "-";
        if (p?.pingMs >= 0) {
          el("netLiveDot").textContent = `${p.netType || "Ağ"} • ${p.pingMs}ms`;
          showToast(`Ping: ${p.pingMs} ms • IP: ${p.localIp}`);
        }
        break;
      }

      case "volumeHud":
        showVolumeHud(p.volume, p.muted);
        break;

      case "dockUpdated":
        renderDock(p || []);
        break;

      case "shelfUpdated":
        renderShelf(p || []);
        break;

      case "clipboardUpdated":
        renderClipboard(p || []);
        break;

      case "searchResults":
        renderSearchResults(p.results || []);
        break;

      case "colorPicked":
        el("lastColorSwatch").style.background = p.hex;
        el("lastColorHex").textContent = p.hex;
        el("lastColorRgb").textContent = p.rgb;
        if (p.colors) state.pickedColors = p.colors;
        renderPalette();
        setExpanded(true);
        switchTab("tools");
        showToast(`${p.hex} panoya kopyalandı!`);
        break;

      case "caffeineChanged":
        syncCaffeineUi(!!p.active);
        showToast(p.active ? "☕ Uyanık Tut aktif (Uyku engellendi)" : "Uyanık Tut kapatıldı");
        break;

      case "settingsUpdated":
        applySettingsToUi(p);
        break;

      case "widgetNewsData":
        renderNewsWidget(p?.items || []);
        if (state.expanded && state.activeTab === "overview") syncExpandedHeight();
        break;

      case "widgetSportsData":
        renderSportsWidget(p?.matches || []);
        if (state.expanded && state.activeTab === "overview") syncExpandedHeight();
        break;

      case "widgetQuickAiResult":
        state.lastQuickAiAnswer = p?.text || "";
        if (el("nwQuickAiOut")) {
          const badge = p?.meta ? `<b style="color:var(--accent)">[${p.meta}]</b> ` : "";
          el("nwQuickAiOut").innerHTML = badge + (p?.text || "").replace(/</g, "&lt;");
        }
        break;

      case "waterUpdated":
        state.waterCountToday = p?.count ?? 0;
        renderWellnessWidget();
        break;

      case "toast":
        if (p?.message) showToast(p.message);
        break;
    }
  });

  // Boot
  state.calSelectedIso = getTodayIso();
  const nextHour = String((new Date().getHours() + 1) % 24).padStart(2, "0");
  el("calTimeInput").value = `${nextHour}:00`;
  el("btnMute").innerHTML = getVolSvg(50, false);
  el("weatherIcon").innerHTML = SVG_ICONS.cloudSun;
  updateClockAndCompact();
  renderCalendar();
  renderPomodoro();
  renderPalette();
  refreshMarketRates();
  send("runNetDiag");
  send("ready");
  setTimeout(reportBounds, 60);
})();
