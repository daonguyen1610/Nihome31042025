/**
 * Fills {name} and {{name}} placeholders in one pass, so a value that holds braces or `$&` is never
 * read as a placeholder or a replacement pattern. Both brace styles work because a seeded text never
 * changes in a database that already has it. An unknown name stays as written.
 */
export function formatPlaceholders(
  text: string,
  params: Record<string, string | number> | undefined,
  formatNumber: (value: number) => string,
): string {
  if (!params) return text;
  return text.replace(/\{\{?([^{}]+)\}\}?/g, (match, name: string) => {
    if (!Object.hasOwn(params, name)) return match;
    const value = params[name];
    return typeof value === "number" ? formatNumber(value) : String(value);
  });
}
