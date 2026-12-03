(() => {
  "use strict";

  const VIDEO_QUALITIES = [
    { value: "best", key: "qualityBest" },
    { value: "2160", key: "quality4k" },
    { value: "1440", key: "quality2k" },
    { value: "1080", key: "quality1080" },
    { value: "720", key: "quality720" },
    { value: "480", key: "quality480" },
    { value: "360", key: "quality360" }
  ];

  const AUDIO_QUALITIES = [
    { value: "320", key: "audio320" },
    { value: "256", key: "audio256" },
    { value: "192", key: "audio192" },
    { value: "128", key: "audio128" }
  ];

  const state = {
    lang: "en",
    theme: "dark",
    settings: null,
    engineStatus: null,
    downloads: [],
    filter: "all",
    selectedFormat: "mp4",
    selectedVideoQuality: "best",
    selectedAudioQuality: "320",
    outputDirectory: "",
    settingPendingFolder: "",
    mediaInfo: null,
    analyzedRawUrl: "",
    analyzing: false
  };

  const pendingRequests = new Map();
  let reqSeq = 1;

  function invoke(action, payload = {}) {
    return new Promise((resolve, reject) => {
      if (!window.chrome || !window.chrome.webview) {
        reject(new Error("WebView2 bridge unavailable"));
        return;
      }
      const id = String(reqSeq++);
      pendingRequests.set(id, { resolve, reject });
      window.chrome.webview.postMessage({ id, action, payload });
    });
  }

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener("message", (event) => {
      const msg = typeof event.data === "string" ? JSON.parse(event.data) : event.data;
      if (!msg) return;

      if (msg.type === "response" && msg.id) {
        const entry = pendingRequests.get(msg.id);
        if (!entry) return;
        pendingRequests.delete(msg.id);
        if (msg.ok) {
          entry.resolve(msg.data);
        } else {
          entry.reject(new Error(msg.error || "Unknown error"));
        }
        return;
      }

      if (msg.type === "event") {
        handleBackendEvent(msg.event, msg.data);
      }
    });
  }

  function t(key, vars = null) {
    const dict = window.PULSE_TRANSLATIONS[state.lang] || window.PULSE_TRANSLATIONS.en;
    let str = dict[key] ?? window.PULSE_TRANSLATIONS.en[key] ?? key;
    if (vars) {
      for (const [k, v] of Object.entries(vars)) {
        str = str.replace(`{${k}}`, String(v));
      }
    }
    return str;
  }

  function $(id) {
    return document.getElementById(id);
  }

  function applyTheme(theme) {
    state.theme = theme === "light" ? "light" : "dark";
    document.documentElement.setAttribute("data-theme", state.theme);
    $("themeIconSun").classList.toggle("hidden", state.theme === "dark");
    $("themeIconMoon").classList.toggle("hidden", state.theme === "light");
  }

  function populateLanguageSelect() {
    const select = $("languageSelect");
    select.innerHTML = "";
    for (const lang of window.PULSE_LANGUAGES) {
      const opt = document.createElement("option");
      opt.value = lang.code;
      opt.textContent = lang.name;
      select.appendChild(opt);
    }
    select.value = state.lang;
  }

  function applyTranslations() {
    document.documentElement.lang = state.lang;
    document.title = `${t("appName")} — ${t("appTagline")}`;

    document.querySelectorAll("[data-i18n]").forEach((el) => {
      el.textContent = t(el.getAttribute("data-i18n"));
    });

    document.querySelectorAll("[data-i18n-placeholder]").forEach((el) => {
      el.setAttribute("placeholder", t(el.getAttribute("data-i18n-placeholder")));
    });

    document.querySelectorAll("[data-i18n-title]").forEach((el) => {
      el.setAttribute("title", t(el.getAttribute("data-i18n-title")));
    });

    renderQualitySelect();
    renderSettingsQualitySelects();
    renderEngineStatus();
    renderPreviewCard();
    renderQueue();
  }

  function renderQualitySelect() {
    const select = $("qualitySelect");
    const isMp3 = state.selectedFormat === "mp3";
    const options = isMp3 ? AUDIO_QUALITIES : VIDEO_QUALITIES;
    const currentVal = isMp3 ? state.selectedAudioQuality : state.selectedVideoQuality;

    select.innerHTML = "";
    for (const item of options) {
      const opt = document.createElement("option");
      opt.value = item.value;
      opt.textContent = t(item.key);
      select.appendChild(opt);
    }
    select.value = currentVal;
  }

  function renderSettingsQualitySelects() {
    const vidSel = $("settingDefaultVideoQuality");
    const audSel = $("settingDefaultAudioQuality");
    const prevVid = vidSel.value || state.settings?.defaultVideoQuality || "best";
    const prevAud = audSel.value || state.settings?.defaultAudioQuality || "320";

    vidSel.innerHTML = "";
    for (const item of VIDEO_QUALITIES) {
      const opt = document.createElement("option");
      opt.value = item.value;
      opt.textContent = t(item.key);
      vidSel.appendChild(opt);
    }
    vidSel.value = normalizeVideoQualityValue(prevVid);

    audSel.innerHTML = "";
    for (const item of AUDIO_QUALITIES) {
      const opt = document.createElement("option");
      opt.value = item.value;
      opt.textContent = t(item.key);
      audSel.appendChild(opt);
    }
    audSel.value = normalizeAudioQualityValue(prevAud);
  }

  function normalizeVideoQualityValue(val) {
    if (!val) return "best";
    const s = String(val).toLowerCase();
    if (s === "best") return "best";
    if (s.includes("2160") || s === "uhd4k") return "2160";
    if (s.includes("1440") || s === "qhd2k") return "1440";
    if (s.includes("1080") || s === "fhd1080") return "1080";
    if (s.includes("720") || s === "hd720") return "720";
    if (s.includes("480") || s === "sd480") return "480";
    if (s.includes("360") || s === "low360") return "360";
    return "best";
  }

  function normalizeAudioQualityValue(val) {
    if (!val) return "320";
    const s = String(val).toLowerCase();
    if (s.includes("256")) return "256";
    if (s.includes("192")) return "192";
    if (s.includes("128")) return "128";
    return "320";
  }

  function detectPlatformClient(url) {
    const lower = (url || "").trim().toLowerCase();
    if (!lower) return "";
    if (lower.includes("youtube.com") || lower.includes("youtu.be")) return "YouTube";
    if (lower.includes("tiktok.com")) return "TikTok";
    if (lower.includes("instagram.com") || lower.includes("instagr.am")) return "Instagram";
    if (lower.includes("x.com") || lower.includes("twitter.com")) return "TwitterX";
    if (lower.includes("facebook.com") || lower.includes("fb.watch")) return "Facebook";
    if (lower.includes("soundcloud.com")) return "SoundCloud";
    if (/^https?:\/\/[^/\s]+\.[^/\s]+/i.test(lower) || /^www\.[^/\s]+\.[^/\s]+/i.test(lower)) return "Other";
    return "";
  }

  function highlightPlatformStrip(url) {
    const detected = detectPlatformClient(url);
    document.querySelectorAll("#platformStrip .platform-chip").forEach((chip) => {
      chip.classList.toggle("active", Boolean(detected) && chip.dataset.platform === detected);
    });
  }

  function renderEngineStatus() {
    const st = state.engineStatus;
    const dot = $("engineDot");
    const pillText = $("enginePillText");
    const banner = $("engineBanner");
    const bannerTitle = $("engineBannerTitle");
    const bannerDesc = $("engineBannerDesc");
    const progressWrap = $("engineProgressWrap");
    const progressBar = $("engineProgressBar");
    const progressStage = $("engineProgressStage");
    const installBtn = $("installEnginesBtn");

    if (!st) return;

    dot.classList.remove("missing", "busy");
    if (st.isBusy) {
      dot.classList.add("busy");
      pillText.textContent = t("engineUpdating");
      banner.classList.remove("hidden");
      progressWrap.classList.remove("hidden");
      progressBar.style.width = `${Math.round(st.progress || 0)}%`;
      const stageMap = {
        downloading_ytdlp: "stageDownloadingYtDlp",
        downloading_ffmpeg: "stageDownloadingFfmpeg",
        extracting_ffmpeg: "stageExtractingFfmpeg"
      };
      progressStage.textContent = `${t(stageMap[st.stage] || "engineUpdating")} (${Math.round(st.progress || 0)}%)`;
      installBtn.disabled = true;
    } else if (!st.ytDlpAvailable || !st.ffmpegAvailable) {
      dot.classList.add("missing");
      pillText.textContent = t("engineMissing");
      banner.classList.remove("hidden");
      progressWrap.classList.add("hidden");
      installBtn.disabled = false;
      bannerTitle.textContent = t("engineBannerTitle");
      bannerDesc.textContent = st.ytDlpAvailable && !st.ffmpegAvailable
        ? t("engineBannerMissingFf")
        : t("engineBannerDesc");
    } else {
      pillText.textContent = t("engineReady");
      banner.classList.add("hidden");
      progressWrap.classList.add("hidden");
      installBtn.disabled = false;
    }

    const ytBadge = $("modalYtDlpStatus");
    const ffBadge = $("modalFfmpegStatus");
    if (ytBadge && ffBadge) {
      ytBadge.textContent = st.ytDlpAvailable
        ? `${t("installedStatus")}${st.ytDlpVersion ? ` (${st.ytDlpVersion})` : ""}`
        : t("missingStatus");
      ytBadge.classList.toggle("missing", !st.ytDlpAvailable);

      ffBadge.textContent = st.ffmpegAvailable
        ? `${t("installedStatus")}${st.ffmpegVersion ? ` (${st.ffmpegVersion})` : ""}`
        : t("missingStatus");
      ffBadge.classList.toggle("missing", !st.ffmpegAvailable);
    }
  }

  function renderPreviewCard() {
    const info = state.mediaInfo;
    const card = $("previewCard");
    if (!info) {
      card.classList.add("hidden");
      return;
    }

    card.classList.remove("hidden");
    const thumb = $("previewThumb");
    if (info.thumbnailUrl) {
      thumb.src = info.thumbnailUrl;
      thumb.classList.remove("hidden");
    } else {
      thumb.removeAttribute("src");
    }

    const dur = $("previewDuration");
    if (info.durationFormatted) {
      dur.textContent = info.durationFormatted;
      dur.classList.remove("hidden");
    } else {
      dur.classList.add("hidden");
    }

    $("previewPlatformBadge").textContent = info.platform === "TwitterX" ? "X / Twitter" : (info.platform || "Web");
    $("previewTitle").textContent = info.title || info.url;
    $("previewUploader").textContent = info.uploader || "";

    const plBadge = $("previewPlaylistBadge");
    const plRow = $("playlistToggleRow");
    if (info.isPlaylist && info.playlistCount > 0) {
      plBadge.textContent = t("playlistDetected", { count: info.playlistCount });
      plBadge.classList.remove("hidden");
      plRow.classList.remove("hidden");
    } else {
      plBadge.classList.add("hidden");
      plRow.classList.add("hidden");
    }
  }

  function localizeError(err) {
    if (!err) return "";
    if (err === "ENGINE_MISSING_YTDLP") return t("errMissingYtDlp");
    if (err === "ENGINE_MISSING_FFMPEG") return t("errMissingFfmpeg");
    if (err === "INVALID_URL") return t("toastInvalidUrl");
    return err;
  }

  function getStatusLabel(status) {
    switch ((status || "").toLowerCase()) {
      case "queued": return t("statusQueued");
      case "fetchinginfo": return t("statusFetchingInfo");
      case "downloading": return t("statusDownloading");
      case "processing": return t("statusProcessing");
      case "completed": return t("statusCompleted");
      case "cancelled": return t("statusCancelled");
      case "failed": return t("statusFailed");
      default: return status || "";
    }
  }

  function renderQueue() {
    const all = state.downloads || [];
    const activeItems = all.filter((d) => ["queued", "fetchinginfo", "downloading", "processing"].includes((d.status || "").toLowerCase()));
    const completedItems = all.filter((d) => (d.status || "").toLowerCase() === "completed");
    const finishedOrStopped = all.filter((d) => ["completed", "cancelled", "failed"].includes((d.status || "").toLowerCase()));

    $("countAll").textContent = String(all.length);
    $("countActive").textContent = String(activeItems.length);
    $("countCompleted").textContent = String(completedItems.length);
    $("clearCompletedBtn").classList.toggle("hidden", finishedOrStopped.length === 0);

    let visible = all;
    if (state.filter === "active") visible = activeItems;
    if (state.filter === "completed") visible = completedItems;

    $("emptyQueueState").classList.toggle("hidden", visible.length > 0);
    const listEl = $("queueList");
    listEl.innerHTML = "";

    for (const item of visible) {
      const statusLower = (item.status || "").toLowerCase();
      const isActive = ["queued", "fetchinginfo", "downloading", "processing"].includes(statusLower);
      const isDone = statusLower === "completed";
      const isFailed = statusLower === "failed";
      const isCancelled = statusLower === "cancelled";
      const pct = Math.max(0, Math.min(100, Math.round((item.progress || 0) * 10) / 10));

      const card = document.createElement("div");
      card.className = "queue-item";

      const thumbHtml = item.thumbnailUrl
        ? `<img src="${escapeHtml(item.thumbnailUrl)}" referrerpolicy="no-referrer" alt="" loading="lazy" />`
        : `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polygon points="5 3 19 12 5 21 5 3" /></svg>`;

      const formatClass = (item.format || "").toLowerCase() === "mp3" ? "format-pill mp3" : "format-pill";
      const formatBadge = `${String(item.format || "MP4").toUpperCase()} · ${escapeHtml(item.qualityBadge || "")}`;

      const metrics = [];
      if (isActive || isDone) {
        metrics.push(`${pct}%`);
      }
      if (item.sizeText) metrics.push(escapeHtml(item.sizeText));
      if (item.speedText && isActive) metrics.push(escapeHtml(item.speedText));
      if (item.etaText && isActive) metrics.push(`ETA ${escapeHtml(item.etaText)}`);

      const actions = [];
      if (isActive) {
        actions.push(`<button class="btn btn-ghost btn-sm" data-act="cancel" data-id="${item.id}" type="button">${escapeHtml(t("actionCancel"))}</button>`);
      }
      if (isDone) {
        actions.push(`<button class="btn btn-secondary btn-sm" data-act="openFile" data-id="${item.id}" type="button">${escapeHtml(t("actionOpenFile"))}</button>`);
        actions.push(`<button class="btn btn-ghost btn-sm" data-act="reveal" data-id="${item.id}" type="button">${escapeHtml(t("actionShowFolder"))}</button>`);
      }
      if (isFailed || isCancelled) {
        actions.push(`<button class="btn btn-secondary btn-sm" data-act="retry" data-id="${item.id}" type="button">${escapeHtml(t("actionRetry"))}</button>`);
      }
      if (!isActive) {
        actions.push(`<button class="btn btn-ghost btn-sm" data-act="remove" data-id="${item.id}" type="button">${escapeHtml(t("actionRemove"))}</button>`);
      }

      const errorHtml = isFailed && item.errorMessage
        ? `<span class="qi-error" title="${escapeHtml(localizeError(item.errorMessage))}">${escapeHtml(localizeError(item.errorMessage))}</span>`
        : "";

      card.innerHTML = `
        <div class="qi-thumb">${thumbHtml}</div>
        <div class="qi-body">
          <div class="qi-top">
            <div class="qi-title" title="${escapeHtml(item.title || item.url)}">${escapeHtml(item.title || item.url)}</div>
            <div class="qi-pills">
              <span class="${formatClass}">${formatBadge}</span>
              <span class="status-pill ${statusLower}">${escapeHtml(getStatusLabel(item.status))}</span>
            </div>
          </div>
          <div class="progress-track">
            <div class="progress-fill ${statusLower}" style="width: ${pct}%"></div>
          </div>
          <div class="qi-sub">
            <div class="qi-metrics">${metrics.join(" · ")}${errorHtml}</div>
          </div>
        </div>
        <div class="qi-actions">${actions.join("")}</div>
      `;

      listEl.appendChild(card);
    }
  }

  function escapeHtml(text) {
    return String(text ?? "")
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;")
      .replaceAll("'", "&#39;");
  }

  function showToast(message, isError = false) {
    const stack = $("toastStack");
    const toast = document.createElement("div");
    toast.className = isError ? "toast error" : "toast";
    toast.textContent = message;
    stack.appendChild(toast);
    setTimeout(() => {
      toast.remove();
    }, 3600);
  }

  function handleBackendEvent(eventName, data) {
    if (eventName === "downloadUpdated" && data) {
      const idx = state.downloads.findIndex((d) => d.id === data.id);
      if (idx >= 0) {
        state.downloads[idx] = data;
      } else {
        state.downloads.unshift(data);
      }
      renderQueue();
    } else if (eventName === "queueChanged" && Array.isArray(data)) {
      state.downloads = data;
      renderQueue();
    } else if (eventName === "engineProgress" && data) {
      state.engineStatus = data;
      renderEngineStatus();
    }
  }

  async function analyzeCurrentUrl() {
    const url = $("urlInput").value.trim();
    if (!url || !detectPlatformClient(url)) {
      showToast(t("toastInvalidUrl"), true);
      return;
    }

    state.analyzing = true;
    $("analyzeBtn").disabled = true;
    $("analyzeSpinner").classList.remove("hidden");
    $("analyzeBtnText").textContent = t("analyzing");

    try {
      const info = await invoke("inspectUrl", { url, allowPlaylist: true });
      state.mediaInfo = info;
      state.analyzedRawUrl = url;
      renderPreviewCard();
    } catch (err) {
      showToast(t("toastAnalyzeFailed", { error: localizeError(err.message) }), true);
    } finally {
      state.analyzing = false;
      $("analyzeBtn").disabled = false;
      $("analyzeSpinner").classList.add("hidden");
      $("analyzeBtnText").textContent = t("analyzeBtn");
    }
  }

  async function startDownload() {
    const url = $("urlInput").value.trim();
    if (!url || !detectPlatformClient(url)) {
      showToast(t("toastInvalidUrl"), true);
      return;
    }

    const playlistMode = document.querySelector('input[name="playlistMode"]:checked')?.value === "full";
    const info = state.mediaInfo && (state.mediaInfo.url === url || state.analyzedRawUrl === url) ? state.mediaInfo : null;

    try {
      await invoke("startDownload", {
        url,
        format: state.selectedFormat,
        videoQuality: state.selectedVideoQuality,
        audioQuality: state.selectedAudioQuality,
        outputDirectory: state.outputDirectory,
        title: info?.title || "",
        uploader: info?.uploader || "",
        thumbnailUrl: info?.thumbnailUrl || "",
        downloadPlaylist: Boolean(info?.isPlaylist && playlistMode)
      });
      showToast(t("toastQueued"));
    } catch (err) {
      showToast(localizeError(err.message), true);
    }
  }

  async function triggerEngineInstall(forceUpdate = false) {
    try {
      const status = await invoke("installEngines", { forceUpdate });
      state.engineStatus = status;
      renderEngineStatus();
      if (status.error) {
        showToast(t("toastEngineFailed", { error: status.error }), true);
      } else if (status.ytDlpAvailable && status.ffmpegAvailable) {
        showToast(t("toastEngineReady"));
      }
    } catch (err) {
      showToast(t("toastEngineFailed", { error: err.message }), true);
    }
  }

  function openSettingsModal() {
    const s = state.settings;
    if (!s) return;
    $("settingDefaultFormat").value = (s.defaultFormat || "mp4").toLowerCase();
    renderSettingsQualitySelects();
    $("settingDefaultVideoQuality").value = normalizeVideoQualityValue(s.defaultVideoQuality);
    $("settingDefaultAudioQuality").value = normalizeAudioQualityValue(s.defaultAudioQuality);
    $("settingConcurrency").value = String(s.maxConcurrentDownloads || 2);
    state.settingPendingFolder = s.outputDirectory || state.outputDirectory;
    $("settingFolderDisplay").textContent = state.settingPendingFolder;
    $("settingFolderDisplay").title = state.settingPendingFolder;
    $("settingEmbedThumbnail").checked = Boolean(s.embedThumbnail);
    $("settingEmbedMetadata").checked = Boolean(s.embedMetadata);
    $("settingAutoAnalyze").checked = Boolean(s.autoAnalyzeClipboard);
    renderEngineStatus();
    $("settingsModal").classList.remove("hidden");
  }

  function closeSettingsModal() {
    $("settingsModal").classList.add("hidden");
  }

  async function saveSettingsFromModal() {
    const payload = {
      defaultFormat: $("settingDefaultFormat").value,
      defaultVideoQuality: $("settingDefaultVideoQuality").value,
      defaultAudioQuality: $("settingDefaultAudioQuality").value,
      maxConcurrentDownloads: Number($("settingConcurrency").value),
      outputDirectory: state.settingPendingFolder,
      embedThumbnail: $("settingEmbedThumbnail").checked,
      embedMetadata: $("settingEmbedMetadata").checked,
      autoAnalyzeClipboard: $("settingAutoAnalyze").checked
    };

    try {
      const saved = await invoke("setSettings", payload);
      state.settings = saved;
      state.outputDirectory = saved.outputDirectory;
      $("outputFolderDisplay").textContent = saved.outputDirectory;
      $("outputFolderDisplay").title = saved.outputDirectory;
      closeSettingsModal();
      showToast(t("toastSettingsSaved"));
    } catch (err) {
      showToast(err.message, true);
    }
  }

  function setFormat(fmt) {
    state.selectedFormat = fmt === "mp3" ? "mp3" : "mp4";
    $("formatMp4Btn").classList.toggle("active", state.selectedFormat === "mp4");
    $("formatMp3Btn").classList.toggle("active", state.selectedFormat === "mp3");
    renderQualitySelect();
  }

  function bindEvents() {
    $("languageSelect").addEventListener("change", async (e) => {
      state.lang = e.target.value;
      applyTranslations();
      await invoke("setSettings", { language: state.lang }).catch(() => {});
    });

    $("themeToggleBtn").addEventListener("click", async () => {
      const nextTheme = state.theme === "dark" ? "light" : "dark";
      applyTheme(nextTheme);
      await invoke("setSettings", { theme: nextTheme }).catch(() => {});
    });

    $("enginePillBtn").addEventListener("click", openSettingsModal);
    $("settingsBtn").addEventListener("click", openSettingsModal);
    $("closeSettingsBtn").addEventListener("click", closeSettingsModal);
    $("cancelSettingsBtn").addEventListener("click", closeSettingsModal);
    $("saveSettingsBtn").addEventListener("click", saveSettingsFromModal);
    $("settingsModal").addEventListener("click", (e) => {
      if (e.target === $("settingsModal")) closeSettingsModal();
    });

    $("installEnginesBtn").addEventListener("click", () => triggerEngineInstall(false));
    $("modalUpdateEnginesBtn").addEventListener("click", () => triggerEngineInstall(true));

    $("urlInput").addEventListener("input", () => {
      const val = $("urlInput").value.trim();
      $("clearUrlBtn").classList.toggle("hidden", !val);
      highlightPlatformStrip(val);
      if (!val) {
        state.mediaInfo = null;
        renderPreviewCard();
      }
    });

    $("urlInput").addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        e.preventDefault();
        analyzeCurrentUrl();
      }
    });

    $("clearUrlBtn").addEventListener("click", () => {
      $("urlInput").value = "";
      $("clearUrlBtn").classList.add("hidden");
      highlightPlatformStrip("");
      state.mediaInfo = null;
      renderPreviewCard();
      $("urlInput").focus();
    });

    $("pasteBtn").addEventListener("click", async () => {
      try {
        const text = await invoke("readClipboard");
        if (!text) {
          showToast(t("toastClipboardEmpty"), true);
          return;
        }
        $("urlInput").value = text;
        $("clearUrlBtn").classList.remove("hidden");
        highlightPlatformStrip(text);
        if (state.settings?.autoAnalyzeClipboard || detectPlatformClient(text)) {
          analyzeCurrentUrl();
        }
      } catch (err) {
        showToast(err.message, true);
      }
    });

    $("analyzeBtn").addEventListener("click", analyzeCurrentUrl);
    $("downloadBtn").addEventListener("click", startDownload);

    $("formatMp4Btn").addEventListener("click", () => setFormat("mp4"));
    $("formatMp3Btn").addEventListener("click", () => setFormat("mp3"));

    $("qualitySelect").addEventListener("change", (e) => {
      if (state.selectedFormat === "mp3") {
        state.selectedAudioQuality = e.target.value;
      } else {
        state.selectedVideoQuality = e.target.value;
      }
    });

    $("browseFolderBtn").addEventListener("click", async () => {
      const picked = await invoke("browseFolder", { initialDirectory: state.outputDirectory }).catch(() => null);
      if (picked) {
        state.outputDirectory = picked;
        $("outputFolderDisplay").textContent = picked;
        $("outputFolderDisplay").title = picked;
        await invoke("setSettings", { outputDirectory: picked }).catch(() => {});
      }
    });

    $("openOutputFolderBtn").addEventListener("click", () => {
      if (state.outputDirectory) {
        invoke("openFolder", { path: state.outputDirectory }).catch(() => {});
      }
    });

    $("settingBrowseFolderBtn").addEventListener("click", async () => {
      const picked = await invoke("browseFolder", { initialDirectory: state.settingPendingFolder }).catch(() => null);
      if (picked) {
        state.settingPendingFolder = picked;
        $("settingFolderDisplay").textContent = picked;
        $("settingFolderDisplay").title = picked;
      }
    });

    document.querySelectorAll(".filter-tab").forEach((tab) => {
      tab.addEventListener("click", () => {
        state.filter = tab.dataset.filter;
        document.querySelectorAll(".filter-tab").forEach((b) => b.classList.toggle("active", b === tab));
        renderQueue();
      });
    });

    $("clearCompletedBtn").addEventListener("click", () => {
      invoke("clearCompleted").catch(() => {});
    });

    $("queueList").addEventListener("click", (e) => {
      const btn = e.target.closest("button[data-act]");
      if (!btn) return;
      const act = btn.dataset.act;
      const id = btn.dataset.id;
      if (act === "cancel") invoke("cancelDownload", { id }).catch(() => {});
      if (act === "retry") invoke("retryDownload", { id }).catch(() => {});
      if (act === "remove") invoke("removeDownload", { id }).catch(() => {});
      if (act === "openFile") invoke("openFile", { id }).catch(() => {});
      if (act === "reveal") invoke("revealFile", { id }).catch(() => {});
    });
  }

  async function bootstrap() {
    populateLanguageSelect();
    bindEvents();

    try {
      const data = await invoke("init");
      state.settings = data.settings;
      state.engineStatus = data.engineStatus;
      state.downloads = data.downloads || [];

      state.lang = data.settings.language || "en";
      $("languageSelect").value = state.lang;
      applyTheme(data.settings.theme || "dark");

      state.selectedFormat = (data.settings.defaultFormat || "mp4").toLowerCase();
      state.selectedVideoQuality = normalizeVideoQualityValue(data.settings.defaultVideoQuality);
      state.selectedAudioQuality = normalizeAudioQualityValue(data.settings.defaultAudioQuality);
      state.outputDirectory = data.settings.outputDirectory || "";

      $("outputFolderDisplay").textContent = state.outputDirectory;
      $("outputFolderDisplay").title = state.outputDirectory;

      setFormat(state.selectedFormat);
      applyTranslations();
    } catch {
      applyTheme("dark");
      applyTranslations();
    }
  }

  document.addEventListener("DOMContentLoaded", bootstrap);
})();
