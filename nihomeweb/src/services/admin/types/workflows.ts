export interface WorkflowStep {
  order: number;
  name: string;
  /** Roles that approve the step: `ROLE`, or `ROLE:GROUP` for one department of a department role. */
  approverRoles: string[];
  /** Role groups whose people approve the step. */
  approverRoleGroups: string[];
  slaHours: number;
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
  issue: "RoleMissing" | "NoHolder";
}

export interface ApproverPerson {
  id: number;
  name: string;
}

export interface ApproverRoleOption {
  /** What a step stores: `ROLE` or `ROLE:GROUP`. */
  value: string;
  name: string;
  labelKey: string | null;
  /** Set when the option is one department of a department role. */
  departmentLabelKey: string | null;
  /** Active people who could be picked for this role and can open the record. */
  people: ApproverPerson[];
}

export interface ApproverRoleGroupOption {
  value: string;
  labelKey: string;
  people: ApproverPerson[];
}

export interface ApproverOptions {
  roles: ApproverRoleOption[];
  roleGroups: ApproverRoleGroupOption[];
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
