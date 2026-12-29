/** Readable name of a stored audit code; the code itself when no translation exists. */
export const auditName = (t: (key: string) => string, kind: string, code: string) => {
  const key = `log.${kind}.${kind === "actorType" ? code.toLowerCase() : code}`;
  const name = t(key);
  return name && name !== key ? name : code;
};
