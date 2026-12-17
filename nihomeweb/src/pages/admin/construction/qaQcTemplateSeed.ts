import type { QaQcTemplateItem } from "./qaQcChecklist";

/** What the dialog opens with: a blank template, or the content of a version to build on. */
export interface QaQcTemplateSeed {
  /** The template whose next version this is; its code stays as it is. */
  versionOf: { code: string } | null;
  code: string;
  nameVi: string;
  items: QaQcTemplateItem[];
}

export interface QaQcTemplateValues {
  code: string;
  nameVi: string;
  schemaJson: string;
}

export const nextChecklistItem = (items: QaQcTemplateItem[]): QaQcTemplateItem => {
  const usedCodes = new Set(items.map((item) => item.code.toLocaleUpperCase()));
  let number = items.length + 1;
  while (usedCodes.has(`C${number}`)) number += 1;
  return { code: `C${number}`, title: "", acceptanceCriteria: "" };
};

export const blankQaQcTemplateSeed = (): QaQcTemplateSeed => ({
  versionOf: null,
  code: "",
  nameVi: "",
  items: [nextChecklistItem([])],
});
