import { createHash } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import path from "node:path";
import process from "node:process";
import tailwindcss from "@tailwindcss/vite";
import vue from "@vitejs/plugin-vue";
import { defineConfig, type Plugin } from "vite";

const host = process.env.TAURI_DEV_HOST;

// Bundles the built app into dist/offline-worker.js so PWA standalone installs
// can cache it offline. Copied from CrystalCode.Web; the worker source lives
// under frontend/src.
function offlineWorker(): Plugin {
  return {
    name: "crystal-offline-worker",
    apply: "build",
    enforce: "post",
    writeBundle(options, bundle) {
      const directory = options.dir;
      if (!directory) return;
      const worker = readFileSync(new URL("./frontend/src/offline-worker.js", import.meta.url), "utf8");
      const publicFiles = ["manifest.json", "favicon.svg", "app-icon-180.png", "app-icon-192.png", "app-icon-512.png"];
      const entryHtml = readFileSync(path.join(directory, "index.html"), "utf8");
      const paths = [...Object.keys(bundle), ...publicFiles].filter((file) => file !== "index.html").sort();
      const manifest = JSON.stringify(paths);
      const hash = createHash("sha256").update(worker).update(entryHtml).update(manifest);
      for (const file of paths) hash.update(readFileSync(path.join(directory, file)));
      const version = hash.digest("hex");
      writeFileSync(
        path.join(directory, "offline-worker.js"),
        `const version = ${JSON.stringify(version)};\nconst entryHtml = ${JSON.stringify(entryHtml)};\nconst files = ${manifest};\n${worker}`,
      );
    },
  };
}

// https://vite.dev/config/
export default defineConfig(() => ({
  plugins: [vue(), tailwindcss(), offlineWorker()],

  resolve: {
    alias: {
      "@": path.resolve(__dirname, "./frontend/src"),
    },
  },

  // Vite options tailored for Tauri development and only applied in `tauri dev` or `tauri build`
  //
  // 1. prevent Vite from obscuring rust errors
  clearScreen: false,
  // 2. tauri expects a fixed port, fail if that port is not available
  server: {
    port: 1420,
    strictPort: true,
    host: host || false,
    hmr: host
      ? {
          protocol: "ws",
          host,
          port: 1421,
        }
      : undefined,
    watch: {
      // 3. tell Vite to ignore watching `tauri`
      ignored: ["**/tauri/**"],
    },
  },
}));