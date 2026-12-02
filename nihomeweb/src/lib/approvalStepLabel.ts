/**
 * The approver of an approval step, with the department when the step names a department
 * role: "Trưởng bộ phận · Cung ứng" (NICON N-05). Two department heads would otherwise read the
 * same. `fallback` is shown when the role has no translation key.
 */
export const stepRoleLabel = (
  t: (key: string) => string,
  step: { roleLabelKey?: string | null; departmentLabelKey?: string | null },
  fallback: string,
): string => {
  const role = step.roleLabelKey ? t(step.roleLabelKey) : fallback;
  return step.departmentLabelKey ? `${role} · ${t(step.departmentLabelKey)}` : role;
};
