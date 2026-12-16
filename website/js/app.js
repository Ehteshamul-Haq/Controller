const RELEASES_API = "https://api.github.com/repos/Ehteshamul-Haq/Controller/releases/latest";

const PREVIEW_SCREENS = {
  "win-dash": {
    title: "Windows Desktop Host — Overview & Active Slots",
    src: "/assets/screen-windows-dashboard.png",
    alt: "Controller Windows Dashboard showing paired device and 4 controller slots"
  },
  "win-mon": {
    title: "Windows Desktop Host — Live Xbox 360 Controller Monitor",
    src: "/assets/screen-windows-monitor.png",
    alt: "Controller Monitor displaying live sticks, triggers, and button presses"
  },
  "and-pad": {
    title: "Android App — Clean Fullscreen Landscape Gamepad",
    src: "/assets/screen-android-gamepad.png",
    alt: "Controller Android landscape multi-touch Xbox 360 gamepad"
  },
  "and-ui": {
    title: "Android App — Home Dashboard & Sensitivity Response Curves",
    src: "/assets/screen-android-overview.png",
    alt: "Controller Android Home and Sensitivity curve configuration screens"
  }
};

function formatBytes(bytes) {
  if (!bytes || bytes <= 0) return "";
  return `(${(bytes / (1024 * 1024)).toFixed(1)} MB)`;
}

async function hydrateReleaseMetadata() {
  try {
    const res = await fetch(RELEASES_API, { headers: { Accept: "application/vnd.github+json" } });
    if (!res.ok) return;
    const data = await res.json();
    const tag = data.tag_name || "v1.0.0";
    document.querySelectorAll("[data-release-version]").forEach((el) => {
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
    // Fallback to static latest-release download links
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

function wirePreviewTabs() {
  const tabs = document.querySelectorAll("[data-preview-key]");
  const img = document.getElementById("preview-image");
  const titleEl = document.getElementById("preview-title");
  if (!tabs.length || !img || !titleEl) return;

  tabs.forEach((btn) => {
    btn.addEventListener("click", () => {
      const key = btn.getAttribute("data-preview-key");
      const entry = PREVIEW_SCREENS[key];
      if (!entry) return;
      tabs.forEach((b) => b.classList.remove("active"));
      btn.classList.add("active");
      img.src = entry.src;
      img.alt = entry.alt;
      titleEl.textContent = entry.title;
    });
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
        btn.textContent = "Copied";
        setTimeout(() => {
          btn.textContent = original;
        }, 1600);
      } catch {
      }
    });
  });
}

function wireMobileNav() {
  const toggle = document.querySelector(".nav-toggle");
  const nav = document.querySelector(".nav-links");
  if (!toggle || !nav) return;

  toggle.addEventListener("click", () => {
    const isOpen = nav.classList.toggle("open");
    toggle.setAttribute("aria-expanded", String(isOpen));
  });

  nav.querySelectorAll("a").forEach((link) => {
    link.addEventListener("click", () => {
      nav.classList.remove("open");
      toggle.setAttribute("aria-expanded", "false");
    });
  });
}

document.addEventListener("DOMContentLoaded", () => {
  const year = new Date().getFullYear();
  document.querySelectorAll("[data-year]").forEach((el) => {
    el.textContent = year;
  });
  wireMobileNav();
  wirePreviewTabs();
  wireCopyButtons();
  hydrateReleaseMetadata();
});
