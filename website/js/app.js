const RELEASES_API = "https://api.github.com/repos/Ehteshamul-Haq/Controller/releases/latest";

const FALLBACK_URLS = {
  installer: "https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/ControllerSetup.exe",
  exe: "https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller.exe",
  apkRelease: "https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller-release.apk",
  apkDebug: "https://github.com/Ehteshamul-Haq/Controller/releases/latest/download/Controller-debug.apk",
  releasesPage: "https://github.com/Ehteshamul-Haq/Controller/releases/latest"
};

function formatBytes(bytes) {
  if (!bytes || bytes <= 0) return "";
  const mb = bytes / (1024 * 1024);
  return `${mb.toFixed(1)} MB`;
}

async function hydrateReleaseMetadata() {
  const versionEls = document.querySelectorAll("[data-release-version]");
  try {
    const res = await fetch(RELEASES_API, { headers: { Accept: "application/vnd.github+json" } });
    if (!res.ok) return;
    const data = await res.json();
    const tag = data.tag_name || "v1.0.0";
    versionEls.forEach((el) => {
      el.textContent = tag;
    });

    if (Array.isArray(data.assets)) {
      const map = new Map(data.assets.map((a) => [a.name, a]));
      bindAsset("ControllerSetup.exe", "[data-dl-installer]", "[data-size-installer]", map);
      bindAsset("Controller.exe", "[data-dl-exe]", "[data-size-exe]", map);
      bindAsset("Controller-release.apk", "[data-dl-apk-release]", "[data-size-apk-release]", map);
      bindAsset("Controller-debug.apk", "[data-dl-apk-debug]", "[data-size-apk-debug]", map);
    }
  } catch {
    // Graceful fallback to static GitHub latest-release download links
  }
}

function bindAsset(name, linkSel, sizeSel, map) {
  const asset = map.get(name);
  if (!asset) return;
  document.querySelectorAll(linkSel).forEach((el) => {
    el.href = asset.browser_download_url;
  });
  document.querySelectorAll(sizeSel).forEach((el) => {
    el.textContent = formatBytes(asset.size);
  });
}

function wireCopyButtons() {
  document.querySelectorAll("[data-copy-target]").forEach((btn) => {
    btn.addEventListener("click", async () => {
      const targetId = btn.getAttribute("data-copy-target");
      const el = document.getElementById(targetId);
      if (!el) return;
      try {
        await navigator.clipboard.writeText(el.textContent.trim());
        const original = btn.textContent;
        btn.textContent = "Copied!";
        setTimeout(() => {
          btn.textContent = original;
        }, 1800);
      } catch {
        // Ignore clipboard errors in restricted frames
      }
    });
  });
}

function setCopyrightYear() {
  const year = new Date().getFullYear();
  document.querySelectorAll("[data-year]").forEach((el) => {
    el.textContent = year;
  });
}

document.addEventListener("DOMContentLoaded", () => {
  setCopyrightYear();
  wireCopyButtons();
  hydrateReleaseMetadata();
});
