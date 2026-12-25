import type { LegalActivationPreview } from "@/services/adminApi";

type Template = LegalActivationPreview["templates"][number];

export const LEGAL_REASON_LIMIT = 1000;

export function matchTemplates(
  templates: Template[],
  projectTypeCode?: string | null,
  scaleBandCode?: string | null,
) {
  const specificity = (item: Template) =>
    Number(!!item.projectTypeCode) + Number(!!item.scaleBandCode);
  const compare = (left: Template, right: Template) =>
    specificity(right) - specificity(left) || (right.priority ?? 0) - (left.priority ?? 0);
  const candidates = templates
    .filter(
      (item) =>
        item.status === "Published" &&
        (!item.projectTypeCode || item.projectTypeCode === projectTypeCode) &&
        (!item.scaleBandCode || item.scaleBandCode === scaleBandCode),
    )
    .sort(compare);
  return candidates.filter((item) => compare(item, candidates[0]) === 0);
}

export const suggestedTemplate = (
  preview: LegalActivationPreview,
  pickedId?: number,
  matches = matchTemplates(preview.templates),
) => {
  if (preview.appliedTemplate) return preview.appliedTemplate;
  if (pickedId !== undefined) return preview.templates.find((item) => item.id === pickedId);
  if (preview.existingWorkPackageId || matches.length !== 1) return undefined;
  return matches[0];
};

export function checklistChanges<T extends { code: string; alreadyExists: boolean }>(
  activePermits: T[],
  selectedCodes: ReadonlySet<string>,
  applyingTemplate: Template | undefined,
  hasPackage: boolean,
) {
  const templateCodes = new Set(
    applyingTemplate?.items.map((item) => item.permitTypeCode.toLowerCase()),
  );
  const selected = new Set(Array.from(selectedCodes, (code) => code.toLowerCase()));
  const newPermits = activePermits.filter((item) => !item.alreadyExists);
  return {
    added: newPermits.filter(({ code }) => {
      const key = code.toLowerCase();
      return selected.has(key) && (applyingTemplate ? !templateCodes.has(key) : hasPackage);
    }),
    removed: newPermits.filter(({ code }) => {
      const key = code.toLowerCase();
      return templateCodes.has(key) && !selected.has(key);
    }),
  };
}

export const needsTemplate = (preview: LegalActivationPreview, template: Template | undefined) =>
  !preview.existingWorkPackageId && !template;

export const permitLocked = (
  permit: { alreadyExists: boolean; requiresSetup: boolean },
  required: boolean,
) => required || permit.alreadyExists || permit.requiresSetup;

export const tickedByDefault = (
  permit: { code: string; requiresSetup: boolean; userTick?: boolean },
  template: Template | undefined,
  hasDossier: boolean,
) => {
  const item = template?.items.find((entry) => entry.permitTypeCode === permit.code);
  return permit.requiresSetup || !!item?.isRequired || (permit.userTick ?? (!hasDossier && !!item));
};
