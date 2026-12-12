import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import test from "node:test";

test("A popover keeps wheel and touch events so a long list scrolls inside a Dialog", async () => {
  const popover = await readFile(
    fileURLToPath(new URL("../src/components/ui/popover.tsx", import.meta.url)),
    "utf8",
  );
  for (const handler of ["onWheel", "onTouchMove"])
    assert.match(
      popover,
      new RegExp(`${handler}=\\{\\(event\\) => event\\.stopPropagation\\(\\)\\}`),
    );
});
