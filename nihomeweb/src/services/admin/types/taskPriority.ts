export interface TaskPriorityChangeResponse {
  id: number;
  fromPriority: string;
  toPriority: string;
  reason: string;
  changedByName: string;
  changedAt: string;
}
