/**
 * The approver of a step, with the department when the step names a department role:
 * "Trưởng bộ phận · Cung ứng" (NICON N-05). Two department heads would otherwise read the same.
 */
export const withDepartment = (
  t: (key: string) => string,
  role: string,
  departmentLabelKey?: string | null,
): string => (departmentLabelKey ? `${role} · ${t(departmentLabelKey)}` : role);
