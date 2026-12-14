/** Opens the package with the task dialog; the same address notifications and emails use. */
export const taskPath = (packageId: number | string, taskId: number | string) =>
  `/admin/work-packages/${packageId}?taskId=${taskId}`;
