(function () {
  "use strict";

  var OWNER = "danils0";
  var REPO = "TTG-Tools";
  var BRANCH_PATH = "feature/archive-unpacker-multi-open";
  var LANGUAGE_DIR = "master/Languages/";
  var RAW_BASE = "https://raw.githubusercontent.com/" + OWNER + "/" + REPO + "/" + BRANCH_PATH + "/" + LANGUAGE_DIR;
  var STORAGE_PREFIX = "ttg-tools-translation-draft-v1:";
  var LANGUAGE_NAMES = {
    uk: "Українська", de: "Deutsch", "es-419": "Español (Latinoamérica)",
    "es-ES": "Español (España)", fr: "Français", it: "Italiano", ja: "日本語",
    "pt-BR": "Português (Brasil)", "pt-PT": "Português (Portugal)", ru: "Русский",
    tr: "Türkçe", "zh-CN": "简体中文", "zh-TW": "繁體中文"
  };

  var state = {
    sourceLines: [], entries: [], values: new Map(), referenceValues: new Map(),
    code: "uk", referenceCode: "", ready: false, newline: "\n"
  };
  var el = {};
  function byId(id) { return document.getElementById(id); }

  function escapeHtml(value) {
    return String(value).replace(/[&<>"']/g, function (ch) {
      return ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" })[ch];
    });
  }

  function parseLine(line) {
    var match = /^(\s*)([A-Za-z0-9_.$@-]+)(\s*=\s*)(.*)$/.exec(line);
    if (!match) return null;
    return { key: match[2], value: match[4], prefix: match[1] + match[2] + match[3] };
  }

  function parseLanguageFile(content) {
    var lines = String(content || "").replace(/^\uFEFF/, "").split(/\r\n|\n|\r/);
    var values = new Map();
    var entries = [];
    var section = "Загальне";
    lines.forEach(function (line) {
      var heading = /^#\s*=+\s*(.*?)\s*=+\s*$/.exec(line);
      if (heading) section = heading[1].trim() || "Загальне";
      var parsed = parseLine(line);
      if (!parsed) return;
      values.set(parsed.key, parsed.value);
      if (parsed.key !== "LanguageName" && parsed.key !== "LanguageCode" && parsed.key !== "Author") {
        entries.push({ key: parsed.key, original: parsed.value, section: section });
      }
    });
    return { lines: lines, values: values, entries: entries };
  }

  function storageKey(code) { return STORAGE_PREFIX + code; }
  function loadDraft(code) {
    try {
      var raw = localStorage.getItem(storageKey(code));
      return raw ? JSON.parse(raw) : null;
    } catch (error) { return null; }
  }

  function setStatus(message, kind) {
    el.loadStatus.textContent = message;
    el.loadStatus.className = "workspace-note" + (kind ? " " + kind : "");
  }

  function saveDraft() {
    if (!state.ready) return;
    var draft = {
      values: Object.fromEntries(state.values),
      languageName: el.languageName.value,
      author: el.author.value,
      savedAt: new Date().toISOString()
    };
    try {
      localStorage.setItem(storageKey(state.code), JSON.stringify(draft));
      setStatus("Чернетку збережено в цьому браузері.", "success");
    } catch (error) {
      setStatus("Браузер не дозволив зберегти чернетку. Завантаж файл, щоб не втратити зміни.", "error");
    }
  }

  function extractTokens(value) {
    return (String(value).match(/\{\d+\}|\\r\\n|\\n|\\r|\\t/g) || []).slice().sort();
  }
  function sameTokens(original, translated) {
    return extractTokens(original).join("\u0000") === extractTokens(translated).join("\u0000");
  }
  function getEntryStatus(entry) {
    var value = state.values.get(entry.key) || "";
    if (!value.trim()) return "missing";
    return sameTokens(entry.original, value) ? "translated" : "warning";
  }

  function updateEntryStatus(row, entry) {
    var status = getEntryStatus(entry);
    row.setAttribute("data-status", status);
    var label = row.querySelector(".entry-status");
    if (status === "missing") label.textContent = "Не перекладено";
    else if (status === "warning") label.textContent = "Перевір плейсхолдери або керівні послідовності";
    else label.textContent = "Готово";
  }

  function updateLanguageOptions() {
    var referenceCode = el.referenceLanguage.value;
    var targetCode = el.targetLanguage.value;
    Array.from(el.referenceLanguage.options).forEach(function (option) {
      option.disabled = !!option.value && option.value === targetCode;
    });
    Array.from(el.targetLanguage.options).forEach(function (option) {
      option.disabled = !!option.value && option.value === referenceCode;
    });
  }

  function updateSummary() {
    var translated = 0, missing = 0, warnings = 0;
    state.entries.forEach(function (entry) {
      var status = getEntryStatus(entry);
      if (status === "translated") translated += 1;
      else if (status === "warning") warnings += 1;
      else missing += 1;
    });
    var total = state.entries.length;
    var percent = total ? Math.round(((translated + warnings) / total) * 100) : 0;
    el.translatedCount.textContent = String(translated);
    el.missingCount.textContent = String(missing);
    el.warningCount.textContent = String(warnings);
    el.progressCaption.textContent = "Заповнено " + (translated + warnings) + " із " + total + " рядків";
    el.progressValue.textContent = percent + "%";
    el.progressFill.style.width = percent + "%";
    el.progressTrack.setAttribute("aria-valuenow", String(percent));
  }

  function populateSections() {
    var seen = new Set();
    state.entries.forEach(function (entry) { seen.add(entry.section); });
    var options = ['<option value="all">Усі розділи</option>'];
    Array.from(seen).forEach(function (section) {
      options.push('<option value="' + escapeHtml(section) + '">' + escapeHtml(section) + "</option>");
    });
    el.sectionFilter.innerHTML = options.join("");
  }

  function renderEntries() {
    var query = el.searchInput.value.trim().toLocaleLowerCase();
    var wantedStatus = el.statusFilter.value;
    var wantedSection = el.sectionFilter.value;
    var shown = [];
    state.entries.forEach(function (entry) {
      var translated = state.values.get(entry.key) || "";
      var reference = state.referenceValues.get(entry.key) || "";
      var status = getEntryStatus(entry);
      var text = (entry.key + " " + entry.original + " " + reference + " " + translated).toLocaleLowerCase();
      if (query && text.indexOf(query) === -1) return;
      if (wantedStatus !== "all" && status !== wantedStatus) return;
      if (wantedSection !== "all" && entry.section !== wantedSection) return;
      shown.push(entry);
    });

    if (!shown.length) {
      el.translationList.innerHTML = '<tr><td class="empty-state" colspan="3">Нічого не знайдено. Спробуй змінити пошуковий запит або фільтри.</td></tr>';
      el.resultCount.textContent = "0 рядків";
      return;
    }

    var html = [], visibleSection = "";
    shown.forEach(function (entry) {
      if (entry.section !== visibleSection) {
        visibleSection = entry.section;
        html.push('<tr class="section-row"><th colspan="3" scope="rowgroup">' + escapeHtml(visibleSection) + "</th></tr>");
      }
      var translated = state.values.get(entry.key) || "";
      var reference = state.referenceValues.get(entry.key) || "";
      var status = getEntryStatus(entry);
      var statusLabel = status === "missing" ? "Не перекладено" :
        (status === "warning" ? "Перевір плейсхолдери або керівні послідовності" : "Готово");
      html.push(
        '<tr class="entry" data-key="' + escapeHtml(entry.key) + '" data-status="' + status + '">' +
          '<td class="source-cell"><code class="entry-key">' + escapeHtml(entry.key) + "</code>" +
          '<div class="original-text">' + escapeHtml(entry.original) + "</div></td>" +
          '<td class="reference-cell"><div class="reference-text' + (reference ? "" : " is-empty") + '">' +
          (reference ? escapeHtml(reference) : "—") + "</div></td>" +
          '<td class="translation-cell"><textarea class="translation-input" rows="2" data-key="' +
          escapeHtml(entry.key) + '" aria-label="Переклад для ' + escapeHtml(entry.key) + '">' +
          escapeHtml(translated) + "</textarea><div class=\"entry-status\">" +
          escapeHtml(statusLabel) + "</div></td></tr>"
      );
    });
    el.translationList.innerHTML = html.join("");
    el.resultCount.textContent = "Показано " + shown.length + " із " + state.entries.length + " рядків";
  }

  function buildOutput() {
    var lines = state.sourceLines.map(function (line) {
      var parsed = parseLine(line);
      if (!parsed) return line;
      var value;
      if (parsed.key === "LanguageName") value = el.languageName.value.trim();
      else if (parsed.key === "LanguageCode") value = el.languageCode.value.trim();
      else if (parsed.key === "Author") value = el.author.value.trim();
      else value = state.values.has(parsed.key) ? state.values.get(parsed.key) : "";
      value = String(value == null ? "" : value).replace(/\r\n?/g, "\n").replace(/\n/g, "\\n");
      return parsed.prefix + value;
    });
    return lines.join(state.newline);
  }

  function getMetadata(parsed) {
    return {
      languageName: parsed.values.get("LanguageName") || "",
      code: parsed.values.get("LanguageCode") || "",
      author: parsed.values.get("Author") || ""
    };
  }

  async function fetchText(fileName) {
    var apiUrl = "https://api.github.com/repos/" + OWNER + "/" + REPO +
      "/contents/" + LANGUAGE_DIR + encodeURIComponent(fileName) +
      "?ref=" + encodeURIComponent(BRANCH_PATH);
    var response = await fetch(apiUrl, {
      method: "GET",
      headers: { "Accept": "application/vnd.github+json" },
      cache: "no-store"
    });
    if (response.status === 404) return null;
    if (!response.ok) throw new Error("GitHub API HTTP " + response.status);
    var file = await response.json();
    if (file.encoding !== "base64" || !file.content) {
      throw new Error("GitHub повернув файл у невідомому форматі.");
    }
    var binary = atob(file.content.replace(/\\s/g, ""));
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i += 1) bytes[i] = binary.charCodeAt(i);
    return new TextDecoder("utf-8").decode(bytes);
  }

  async function loadReference(code) {
    state.referenceCode = code;
    state.referenceValues = new Map();
    updateLanguageOptions();
    if (!code) {
      renderEntries();
      setStatus("Обери мову в середній колонці, щоб бачити її переклад поруч з оригіналом.");
      return;
    }
    setStatus("Завантаження мови для порівняння: " + code + "…");
    try {
      var content = await fetchText(code + ".lang");
      if (content === null) throw new Error("Файл " + code + ".lang відсутній.");
      var parsed = parseLanguageFile(content);
      state.entries.forEach(function (entry) {
        state.referenceValues.set(entry.key, parsed.values.get(entry.key) || "");
      });
      renderEntries();
      setStatus("Мову для порівняння завантажено: " + (LANGUAGE_NAMES[code] || code) + ".", "success");
    } catch (error) {
      renderEntries();
      setStatus("Не вдалося завантажити мову для порівняння: " + error.message, "error");
    }
  }

  async function loadTarget(code, useDraft) {
    state.code = code;
    el.targetLanguage.value = code;
    el.languageCode.value = code;
    el.languageName.value = LANGUAGE_NAMES[code] || "";
    el.author.value = "";
    if (el.referenceLanguage.value === code) {
      el.referenceLanguage.value = "";
      state.referenceCode = "";
      state.referenceValues = new Map();
    }
    updateLanguageOptions();
    setStatus("Завантаження " + code + ".lang…");

    var targetText;
    try {
      targetText = await fetchText(RAW_BASE + encodeURIComponent(code) + ".lang");
    } catch (error) {
      throw new Error("Не вдалося завантажити " + code + ".lang: " + error.message);
    }

    var target = targetText ? parseLanguageFile(targetText) : null;
    state.values = new Map();
    state.entries.forEach(function (entry) {
      state.values.set(entry.key, target && target.values.has(entry.key) ? target.values.get(entry.key) : "");
    });

    if (target) {
      var metadata = getMetadata(target);
      if (metadata.languageName) el.languageName.value = metadata.languageName;
      if (metadata.author) el.author.value = metadata.author;
    }

    if (useDraft !== false) {
      var draft = loadDraft(code);
      if (draft) {
        if (draft.values && typeof draft.values === "object") {
          Object.keys(draft.values).forEach(function (key) {
            if (state.values.has(key)) state.values.set(key, String(draft.values[key]));
          });
        }
        if (typeof draft.languageName === "string") el.languageName.value = draft.languageName;
        if (typeof draft.author === "string") el.author.value = draft.author;
        setStatus("Відновлено локальну чернетку для " + code + ".", "success");
      } else if (targetText) {
        setStatus("Завантажено " + code + ".lang з репозиторію.");
      } else {
        setStatus("Файл " + code + ".lang ще відсутній. Створено новий шаблон на основі en.lang.");
      }
    }

    state.ready = true;
    el.downloadButton.disabled = false;
    updateLanguageOptions();
    updateSummary();
    renderEntries();
  }

  function downloadOutput() {
    var code = el.languageCode.value.trim();
    if (!/^[A-Za-z0-9-]{2,12}$/.test(code)) {
      setStatus("Перевір код мови: дозволені латинські літери, цифри та дефіс.", "error");
      el.languageCode.focus();
      return;
    }
    if (!el.languageName.value.trim()) {
      setStatus("Вкажи назву мови.", "error");
      el.languageName.focus();
      return;
    }
    var blob = new Blob([buildOutput()], { type: "text/plain;charset=utf-8" });
    var url = URL.createObjectURL(blob);
    var anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = code + ".lang";
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
    saveDraft();
    setStatus("Файл " + code + ".lang підготовлено для завантаження.", "success");
  }

  async function importFile(file) {
    if (!file) return;
    try {
      var parsed = parseLanguageFile(await file.text());
      state.values = new Map();
      state.entries.forEach(function (entry) {
        state.values.set(entry.key, parsed.values.get(entry.key) || "");
      });
      var metadata = getMetadata(parsed);
      if (metadata.languageName) el.languageName.value = metadata.languageName;
      if (metadata.code) {
        el.languageCode.value = metadata.code;
        if (Array.from(el.targetLanguage.options).some(function (option) { return option.value === metadata.code; })) {
          el.targetLanguage.value = metadata.code;
          state.code = metadata.code;
        }
      }
      if (metadata.author) el.author.value = metadata.author;
      updateLanguageOptions();
      updateSummary();
      renderEntries();
      saveDraft();
      setStatus("Імпортовано " + file.name + ". Перевір рядки та завантаж оновлений файл.", "success");
    } catch (error) {
      setStatus("Не вдалося прочитати файл: " + error.message, "error");
    }
  }

  async function resetCurrent() {
    var code = state.code;
    try { localStorage.removeItem(storageKey(code)); } catch (error) {}
    try {
      await loadTarget(code, false);
      setStatus("Чернетку скасовано. Завантажено версію з GitHub.", "success");
    } catch (error) {
      setStatus(error.message, "error");
    }
  }

  function attachEvents() {
    el.targetLanguage.addEventListener("change", async function () {
      try { await loadTarget(el.targetLanguage.value, true); }
      catch (error) { setStatus(error.message, "error"); }
    });
    el.referenceLanguage.addEventListener("change", function () {
      loadReference(el.referenceLanguage.value);
    });

    el.translationList.addEventListener("input", function (event) {
      var input = event.target;
      if (!input.classList.contains("translation-input")) return;
      var key = input.getAttribute("data-key");
      state.values.set(key, input.value);
      var entry = state.entries.find(function (item) { return item.key === key; });
      var row = input.closest(".entry");
      if (entry && row) updateEntryStatus(row, entry);
      updateSummary();
      saveDraft();
    });

    el.searchInput.addEventListener("input", renderEntries);
    el.statusFilter.addEventListener("change", renderEntries);
    el.sectionFilter.addEventListener("change", renderEntries);
    [el.languageName, el.languageCode, el.author].forEach(function (control) {
      control.addEventListener("input", saveDraft);
    });

    el.downloadButton.addEventListener("click", downloadOutput);
    el.importButton.addEventListener("click", function () { el.fileInput.click(); });
    el.fileInput.addEventListener("change", function () {
      importFile(el.fileInput.files && el.fileInput.files[0]);
      el.fileInput.value = "";
    });
    el.resetButton.addEventListener("click", function () {
      if (window.confirm("Скасувати локальну чернетку та знову завантажити файл із GitHub?")) resetCurrent();
    });
  }

  async function init() {
    el = {
      targetLanguage: byId("target-language"),
      referenceLanguage: byId("reference-language"),
      languageName: byId("language-name"), languageCode: byId("language-code"),
      author: byId("translator-name"),
      progressCaption: byId("progress-caption"), progressValue: byId("progress-value"),
      progressFill: byId("progress-fill"), progressTrack: byId("progress-track"),
      loadStatus: byId("load-status"), translatedCount: byId("translated-count"),
      missingCount: byId("missing-count"), warningCount: byId("warning-count"),
      downloadButton: byId("download-button"), importButton: byId("import-button"),
      fileInput: byId("file-input"), resetButton: byId("reset-button"),
      searchInput: byId("search-input"), statusFilter: byId("status-filter"),
      sectionFilter: byId("section-filter"), translationList: byId("translation-list"),
      resultCount: byId("result-count")
    };
    attachEvents();
    updateLanguageOptions();
    try {
      setStatus("Завантаження англійського шаблону…");
      var source = await fetchText("en.lang");
      if (source === null) throw new Error("Не знайдено master/Languages/en.lang у вибраній гілці.");
      state.sourceLines = source.replace(/^\uFEFF/, "").split(/\r\n|\n|\r/);
      state.newline = source.indexOf("\r\n") !== -1 ? "\r\n" : "\n";
      state.entries = parseLanguageFile(source).entries;
      populateSections();
      await loadTarget("uk", true);
      if (el.referenceLanguage.value) {
        await loadReference(el.referenceLanguage.value);
      }
      renderEntries();
    } catch (error) {
      setStatus(error.message + " Перевір доступність GitHub Pages та підключення до мережі.", "error");
      el.translationList.innerHTML = '<tr><td class="empty-state" colspan="3">Не вдалося завантажити мовний шаблон. Онови сторінку або відкрий англійський файл безпосередньо на GitHub.</td></tr>';
    }
  }

  document.addEventListener("DOMContentLoaded", init);
})();