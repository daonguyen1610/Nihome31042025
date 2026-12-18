export interface WorkflowStep {
  order: number;
  name: string;
  /** The approval permission of the step. */
  approverPermission: string;
  /** More permissions that decide the step too, one person each, in order (not for every flow). */
  additionalApproverPermissions?: string[] | null;
  slaHours: number;
  requireAllApprovers: boolean;
  conditionExpression?: string | null;
}

export interface WorkflowConfig {
  id: number;
  module: string;
  action: string;
  name: string;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
  steps: WorkflowStep[];
  /** Steps of an active workflow that nobody can approve today. */
  stepIssues?: WorkflowStepIssue[];
  createdAt: string;
  updatedAt: string;
}

export interface WorkflowStepIssue {
  order: number;
  permission: string;
  labelKey?: string | null;
  issue: "PermissionUnknown" | "NoHolder";
}

export interface ApprovalPermission {
  code: string;
  labelKey: string;
  /** Names of the active people who hold the permission, so ADMIN sees who a step reaches. */
  people: string[];
  /** Roles that grant it, only to narrow the list in the editor: a step stores the permission. */
  roles: ApprovalPermissionRole[];
}

export interface ApprovalPermissionRole {
  roleId: number;
  name: string;
  labelKey: string | null;
  groupId: number | null;
  groupLabelKey: string | null;
}

export interface UpsertWorkflowConfigRequest {
  module: string;
  action: string;
  name: string;
  description?: string | null;
  isActive: boolean;
  sortOrder: number;
  steps: WorkflowStep[];
}
