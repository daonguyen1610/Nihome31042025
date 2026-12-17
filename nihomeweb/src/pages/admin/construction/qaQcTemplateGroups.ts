/** The fields of a template version that grouping needs. */
export interface QaQcTemplateVersion {
  id: number;
  code: string;
  nameVi: string;
  version: number;
  isPublished: boolean;
}

/** All the versions of one template code, newest first, with the ones people act on picked out. */
export interface QaQcTemplateGroup<T extends QaQcTemplateVersion> {
  code: string;
  /** The name of the newest version; a new version may rename the template. */
  name: string;
  versions: T[];
  latest: T;
  /** The newest published version: the one a new dossier uses. */
  inUse: T | null;
  /** A draft newer than the version in use, waiting to be published. */
  pendingDraft: T | null;
}

export function groupQaQcTemplates<T extends QaQcTemplateVersion>(
  templates: readonly T[],
): QaQcTemplateGroup<T>[] {
  const byCode = new Map<string, T[]>();
  for (const template of templates) {
    byCode.set(template.code, [...(byCode.get(template.code) ?? []), template]);
  }
  return [...byCode.entries()]
    .map(([code, rows]) => {
      const versions = [...rows].sort((a, b) => b.version - a.version);
      const latest = versions[0];
      const inUse = versions.find((row) => row.isPublished) ?? null;
      return {
        code,
        name: latest.nameVi,
        versions,
        latest,
        inUse,
        pendingDraft: !latest.isPublished ? latest : null,
      };
    })
    .sort((a, b) => a.code.localeCompare(b.code, "vi", { numeric: true }));
}
