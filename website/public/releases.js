(() => {
  "use strict";
  const repo = "iLoopak/trias-fps";
  const title = document.getElementById("release-title");
  const status = document.getElementById("release-status");
  const list = document.getElementById("release-assets");
  const notes = document.getElementById("release-notes");
  const checksum = document.getElementById("release-checksum");
  const fallbackStatus = status.textContent;
  const allowed = /\.(zip|7z|tar\.gz|tgz|exe|msi|dmg|pkg|appimage|deb|rpm|apk)$/i;
  function safeLink(raw, prefix) {
    try { const u = new URL(raw); return u.origin === "https://github.com" && u.pathname.startsWith("/" + repo + "/releases/" + prefix) ? u.href : null; } catch { return null; }
  }
  function size(bytes) {
    if (!Number.isFinite(bytes) || bytes < 0) return "";
    if (bytes < 1024) return bytes + " B";
    if (bytes < 1048576) return (bytes / 1024).toFixed(1) + " KB";
    if (bytes < 1073741824) return (bytes / 1048576).toFixed(1) + " MB";
    return (bytes / 1073741824).toFixed(2) + " GB";
  }
  function assets(release) {
    return (Array.isArray(release.assets) ? release.assets : []).filter(a => a.state === "uploaded" && typeof a.name === "string" && allowed.test(a.name) && safeLink(a.browser_download_url, "download/"));
  }
  function platform(name) {
    if (/windows|win64|win[-_]?x64/i.test(name)) return "Windows x64";
    if (/macos|mac[-_]|\.dmg$/i.test(name)) return /universal/i.test(name) ? "macOS Universal" : "macOS";
    if (/linux|appimage/i.test(name)) return "Linux";
    return "";
  }
  async function load() {
    status.textContent = fallbackStatus + " · Checking for updates…";
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 8000);
    try {
      const response = await fetch("https://api.github.com/repos/" + repo + "/releases?per_page=30", { headers: { Accept: "application/vnd.github+json" }, signal: controller.signal });
      if (!response.ok) throw new Error("Release lookup failed");
      const releases = await response.json();
      if (!Array.isArray(releases)) throw new Error("Unexpected release data");
      const available = releases.filter(r => !r.draft && assets(r).length).sort((a,b) => Date.parse(b.published_at || b.created_at) - Date.parse(a.published_at || a.created_at));
      const release = available[0];
      if (!release) { title.textContent = "No published builds found"; status.textContent = "Check the release archive for availability."; list.replaceChildren(); list.hidden = true; notes.href = "https://github.com/" + repo + "/releases"; notes.textContent = "Release archive"; checksum.hidden = true; checksum.removeAttribute("href"); return; }
      title.textContent = release.name || release.tag_name || "Latest build";
      const published = new Date(release.published_at);
      status.textContent = [release.prerelease ? "Pre-release / experimental" : "Public release", release.tag_name, Number.isFinite(published.getTime()) ? published.toLocaleDateString("en", {dateStyle:"medium"}) : ""].filter(Boolean).join(" · ");
      const link = safeLink(release.html_url, "tag/");
      if (link) { notes.href = link; notes.textContent = "Release notes"; } else { notes.href = "https://github.com/" + repo + "/releases"; notes.textContent = "Release archive"; }
      const hash = (release.assets || []).find(a => a.state === "uploaded" && /^SHA256SUMS(?:\.txt)?$/i.test(a.name || "") && safeLink(a.browser_download_url, "download/"));
      checksum.hidden = !hash;
      if (hash) checksum.href = safeLink(hash.browser_download_url, "download/"); else checksum.removeAttribute("href");
      const fragment = document.createDocumentFragment();
      for (const asset of assets(release).sort((a,b) => (platform(a.name) === "Windows x64" ? 0 : 1) - (platform(b.name) === "Windows x64" ? 0 : 1))) {
        const li = document.createElement("li"), a = document.createElement("a"), body = document.createElement("span"), name = document.createElement("strong"), meta = document.createElement("small"), arrow = document.createElement("span");
        a.className = "asset"; a.href = safeLink(asset.browser_download_url, "download/");
        name.textContent = asset.label || platform(asset.name) || asset.name; meta.textContent = [name.textContent !== asset.name ? asset.name : "", size(asset.size)].filter(Boolean).join(" · ");
        arrow.textContent = "↓"; arrow.setAttribute("aria-hidden", "true");
        body.append(name, meta); a.append(body, arrow); li.append(a); fragment.append(li);
      }
      list.replaceChildren(fragment);
      list.hidden = false;
    } catch { status.textContent = fallbackStatus + " · Live lookup unavailable; check All releases for newer builds."; }
    finally { clearTimeout(timeout); }
  }
  load();
})();