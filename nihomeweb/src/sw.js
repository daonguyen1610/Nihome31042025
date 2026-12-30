const prefix = "nicon-punch-";
const cacheName = prefix + "__VERSION__";
const assets = __ASSETS__;

self.addEventListener("install", (event) => {
  event.waitUntil(
    caches.open(cacheName).then((cache) => {
      const requests = assets.map((url) => new Request(url, { cache: "reload" }));
      return cache.addAll(requests);
    }),
  );
});

// Wait for old tabs to close before retiring their shell. IndexedDB has its own lifecycle.
self.addEventListener("activate", (event) => {
  event.waitUntil(
    (async () => {
      for (const name of await caches.keys()) {
        if (name.startsWith(prefix) && name !== cacheName) await caches.delete(name);
      }
      await self.clients.claim();
    })(),
  );
});

self.addEventListener("fetch", (event) => {
  const { request } = event;
  const url = new URL(request.url);
  if (request.method !== "GET" || url.origin !== self.location.origin) return;
  const cached = async (path) => (await caches.open(cacheName)).match(path);
  if (request.mode === "navigate") {
    if (
      url.pathname === "/admin/construction/bch/qa-qc" &&
      url.searchParams.get("tab") === "punchlist"
    ) {
      event.respondWith(
        (async () => {
          const shell = await cached("/index.html").catch(() => undefined);
          if (!shell) return fetch(request);
          const controller = new AbortController();
          const timer = setTimeout(() => controller.abort(), 5000);
          try {
            return await fetch(request, { signal: controller.signal });
          } catch {
            return shell;
          } finally {
            clearTimeout(timer);
          }
        })(),
      );
    }
  } else if (!url.search && assets.includes(url.pathname)) {
    event.respondWith(cached(url.pathname).then((response) => response || fetch(request)));
  }
});
