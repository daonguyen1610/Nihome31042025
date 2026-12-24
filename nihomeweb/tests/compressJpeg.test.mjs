import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/compressJpeg.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { compressJpeg } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const mb = 1024 * 1024;
const jpeg = "image/jpeg";
const photo = (size = mb + 1, type = jpeg, name = "punch.jpg") =>
  new File([new Uint8Array(size)], name, { type, lastModified: 123 });

function mockCanvas(t, { width = 4000, height = 3000, blob = photo(100) } = {}) {
  const bitmap = { width, height, close: t.mock.fn() };
  const drawImage = t.mock.fn();
  const toBlob = t.mock.fn((callback) => callback(blob));
  const canvas = { getContext: () => ({ drawImage }), toBlob };
  globalThis.createImageBitmap = t.mock.fn(async () => bitmap);
  globalThis.document = { createElement: () => canvas };
  t.after(() => {
    delete globalThis.createImageBitmap;
    delete globalThis.document;
  });
  return { bitmap, drawImage, toBlob };
}

test("skips JPEGs up to 1 MB, PNGs and videos", async (t) => {
  mockCanvas(t);
  for (const file of [
    photo(mb),
    photo(mb + 1, "image/png", "punch.png"),
    photo(mb + 1, "video/mp4", "punch.mp4"),
  ]) {
    assert.strictEqual(await compressJpeg(file), file);
  }
  assert.equal(globalThis.createImageBitmap.mock.callCount(), 0);
});

for (const [width, height, outputWidth, outputHeight] of [
  [4000, 3000, 2048, 1536],
  [3000, 4000, 1536, 2048],
  [1600, 1200, 1600, 1200],
]) {
  test(`encodes an oriented ${width} × ${height} JPEG at quality 0.8`, async (t) => {
    const file = photo();
    const blob = new Blob(["encoded JPEG"], { type: jpeg });
    const { bitmap, drawImage, toBlob } = mockCanvas(t, { width, height, blob });

    const result = await compressJpeg(file);

    assert.deepEqual(globalThis.createImageBitmap.mock.calls[0].arguments, [
      file,
      {
        imageOrientation: "from-image",
      },
    ]);
    assert.deepEqual(drawImage.mock.calls[0].arguments, [bitmap, 0, 0, outputWidth, outputHeight]);
    assert.deepEqual(toBlob.mock.calls[0].arguments.slice(1), [jpeg, 0.8]);
    assert.equal(bitmap.close.mock.callCount(), 1);
    assert.equal(result.name, file.name);
    assert.equal(result.type, file.type);
    assert.equal(result.lastModified, file.lastModified);
    assert.deepEqual(await result.arrayBuffer(), await blob.arrayBuffer());
  });
}

test("keeps the original JPEG when decoding fails", async (t) => {
  const file = photo();
  const { drawImage } = mockCanvas(t);
  globalThis.createImageBitmap.mock.mockImplementation(async () => {
    throw new Error("invalid JPEG");
  });

  assert.strictEqual(await compressJpeg(file), file);
  assert.equal(drawImage.mock.callCount(), 0);
});

test("keeps the original JPEG when encoding fails or produces a file of equal or greater size", async (t) => {
  const file = photo();
  const { bitmap, toBlob } = mockCanvas(t);

  for (const blob of [null, photo(file.size), photo(file.size + 1)]) {
    toBlob.mock.mockImplementationOnce((callback) => callback(blob));
    assert.strictEqual(await compressJpeg(file), file);
  }
  assert.equal(bitmap.close.mock.callCount(), 3);
});
