import { defineConfig } from "vite";
import react from "@vitejs/plugin-react-swc";
import fs from "node:fs";
import path from "path";
import { createHash } from "node:crypto";

type AppSettings = {
  Logging?: {
    Frontend?: {
      AppName?: string;
      ApiName?: string;
      MessageType?: string;
      ThreadName?: string;
    };
  };
};

const readAppSettings = (filename: string): AppSettings => {
  const candidates = [
    path.resolve(import.meta.dirname, `../nihomebackend/${filename}`),
    path.resolve("/app", filename),
  ];
  const settingsPath = candidates.find((candidate) => fs.existsSync(candidate));
  if (!settingsPath)
    throw new Error(`Cannot find backend ${filename} for frontend logging configuration.`);
  return JSON.parse(fs.readFileSync(settingsPath, "utf8")) as AppSettings;
};

const loadFrontendLogging = (mode: string) => {
  const base = readAppSettings("appsettings.json").Logging?.Frontend ?? {};
  const environment =
    mode === "development"
      ? (readAppSettings("appsettings.Development.json").Logging?.Frontend ?? {})
      : {};
  return {
    AppName: "NihomeWeb",
    ApiName: "Nihome SPA",
    MessageType: "browser_log",
    ThreadName: "browser-main",
    ...base,
    ...environment,
  };
};

// https://vitejs.dev/config/
export default defineConfig(({ mode }) => ({
  define: {
    __NIHOME_LOGGING_CONFIG__: JSON.stringify(loadFrontendLogging(mode)),
  },
  server: {
    host: "::",
    port: 8080,
    proxy: process.env.VITE_API_PROXY_TARGET
      ? {
          "/api": process.env.VITE_API_PROXY_TARGET,
          "/files": process.env.VITE_API_PROXY_TARGET,
          "/images": process.env.VITE_API_PROXY_TARGET,
          // Seeded static assets are served by the backend in CI; proxy them
          // here too so local E2E exercises the same paths.
          "/process-assets": process.env.VITE_API_PROXY_TARGET,
        }
      : undefined,
    hmr: {
      overlay: false,
    },
  },
  plugins: [
    react(),
    {
      name: "punch-offline-shell",
      apply: "build",
      enforce: "post",
      generateBundle(_, bundle) {
        const files = new Set([
          "/index.html",
          "/manifest.webmanifest",
          "/favicon.svg",
          "/icons/nicon-180.png",
          "/icons/nicon-192.png",
          "/icons/nicon-512.png",
        ]);
        function include(name: string) {
          if (files.has("/" + name)) return;
          files.add("/" + name);
          const chunk = bundle[name];
          if (chunk?.type === "chunk") chunk.imports.forEach(include);
        }
        for (const file of Object.values(bundle)) {
          if (
            file.type === "chunk"
              ? file.isEntry || file.facadeModuleId?.endsWith("/BchQaQcPortal.tsx")
              : /\.(css|woff2?|ttf)$/.test(file.fileName)
          )
            include(file.fileName);
        }
        const worker = fs.readFileSync(path.join(import.meta.dirname, "src/sw.js"), "utf8");
        const assets = JSON.stringify([...files]);
        const version = createHash("sha256").update(worker).update(assets).digest("hex");
        this.emitFile({
          type: "asset",
          fileName: "sw.js",
          source: worker.replace("__ASSETS__", assets).replace("__VERSION__", version),
        });
      },
    },
  ],
  resolve: {
    alias: {
      "@": path.resolve(import.meta.dirname, "./src"),
    },
    dedupe: [
      "react",
      "react-dom",
      "react/jsx-runtime",
      "react/jsx-dev-runtime",
      "@tanstack/react-query",
      "@tanstack/query-core",
    ],
  },
}));
