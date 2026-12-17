// SessionStart hook: install the project's CLI tools when a machine lacks them.
// graphify backs the graphify hooks in .claude/settings.json; specify runs spec-kit.
import { spawnSync } from "node:child_process";
import { existsSync, readdirSync } from "node:fs";
import { homedir } from "node:os";
import { delimiter, join } from "node:path";

const home = homedir();
const isWindows = process.platform === "win32";
// uv tools land in ~/.local/bin, which a fresh install has not put on PATH yet.
process.env.PATH = [join(home, ".local", "bin"), join(home, ".cargo", "bin"), process.env.PATH].join(delimiter);

const ok = (cmd) => spawnSync(cmd, { shell: true, stdio: "ignore", timeout: 170_000 }).status === 0;
const quote = (path) => `"${path}"`;

function findUv() {
  if (ok("uv --version")) return "uv";
  if (!isWindows) return null;
  // winget puts uv.exe in its package folder and does not always link it onto PATH.
  const packages = join(process.env.LOCALAPPDATA ?? "", "Microsoft", "WinGet", "Packages");
  if (!existsSync(packages)) return null;
  const dir = readdirSync(packages).find((name) => name.startsWith("astral-sh.uv"));
  const exe = dir && join(packages, dir, "uv.exe");
  return exe && existsSync(exe) ? quote(exe) : null;
}

// Claude Code plugins install through the claude CLI, not uv. `marketplace` is null when
// the plugin's marketplace ships with Claude Code (anthropic-plugin-directory).
const plugins = [
  { id: "egm@egm", marketplace: "google/elephant-goldfish-model", use: "/egm:egm-review" },
  { id: "superdesign@anthropic-plugin-directory", marketplace: null, use: "/superdesign:superdesign" },
];
const pluginList = spawnSync("claude plugin list", { shell: true, encoding: "utf8", timeout: 60_000 });
// A failed `claude plugin list` (CLI missing or too old) skips the install instead of guessing.
if (pluginList.status === 0) {
  for (const plugin of plugins.filter((p) => !pluginList.stdout.includes(p.id))) {
    const addMarketplace = plugin.marketplace ? `claude plugin marketplace add ${plugin.marketplace} && ` : "";
    const command = `${addMarketplace}claude plugin install ${plugin.id}`;
    console.log(
      ok(command)
        ? `Plugin ${plugin.id} was missing; installed it. Start a new session to use ${plugin.use}.`
        : `Could not install plugin ${plugin.id}. Run: ${command}`,
    );
  }
}

const tools = [
  { name: "graphify", check: "graphify --version", pkg: "graphifyy" },
  { name: "specify", check: "specify --version", pkg: "specify-cli" },
];
const missing = tools.filter((tool) => !ok(tool.check));
if (missing.length === 0) process.exit(0);

let uv = findUv();
if (!uv) {
  ok(
    isWindows
      ? "winget install --id astral-sh.uv -e --silent --accept-package-agreements --accept-source-agreements"
      : "curl -LsSf https://astral.sh/uv/install.sh | sh",
  );
  uv = findUv();
}

const failed = [];
for (const tool of missing) {
  if (uv && ok(`${uv} tool install ${tool.pkg}`) && ok(tool.check)) {
    console.log(`${tool.name} was missing; installed it with uv (${tool.pkg}).`);
  } else {
    failed.push(tool);
  }
}

if (failed.length > 0) {
  console.log(
    `Could not install ${failed.map((t) => t.name).join(", ")} automatically. ` +
      "Install uv (https://docs.astral.sh/uv/), then run: " +
      failed.map((t) => `uv tool install ${t.pkg}`).join(" && "),
  );
}
