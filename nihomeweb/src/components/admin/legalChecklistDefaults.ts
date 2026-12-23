import type { LegalActivationPreview } from "@/services/adminApi";

type Template = LegalActivationPreview["templates"][number];

export const suggestedTemplate = (preview: LegalActivationPreview, pickedId?: number) => {
  if (preview.appliedTemplate) return preview.appliedTemplate;
  if (pickedId !== undefined) return preview.templates.find((item) => item.id === pickedId);
  if (preview.existingWorkPackageId || preview.templates.length !== 1) return undefined;
  return preview.templates[0];
};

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
