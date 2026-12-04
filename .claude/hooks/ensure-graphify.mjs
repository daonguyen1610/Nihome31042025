// SessionStart hook: install the graphify CLI (PyPI package graphifyy) when it is missing,
// because the graphify hooks in .claude/settings.json call it on every search and read.
import { spawnSync } from "node:child_process";

const run = (cmd) => spawnSync(cmd, { shell: true, stdio: "ignore", timeout: 170_000 }).status === 0;

if (run("graphify --version")) process.exit(0);

const installers = [
  ["uv --version", "uv tool install graphifyy"],
  ["pipx --version", "pipx install graphifyy"],
  ["python3 -m pip --version", "python3 -m pip install --user graphifyy"],
  ["python -m pip --version", "python -m pip install --user graphifyy"],
  ["py -m pip --version", "py -m pip install --user graphifyy"],
];

for (const [probe, install] of installers) {
  if (!run(probe)) continue;
  if (run(install) && run("graphify --version")) {
    console.log(`graphify was missing; installed it with: ${install}`);
    process.exit(0);
  }
}

console.log(
  "graphify is not installed and could not be installed automatically. " +
    "Install Python 3.10+ (or uv), then run: uv tool install graphifyy (or pip install graphifyy). " +
    "Until then, graphify commands and hooks do not work.",
);
