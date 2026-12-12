/**
 * Who the server accepts as approver of a design task (`DetailDesignScheduleService`): a Design Lead of
 * the project, of the Design module or of a discipline, or the user assigned as Design Lead of the dossier.
 * Kept free of imports so it can be unit-tested directly.
 */
type ApproverRole = {
  roleCode: string;
  scope: string;
  scopeValue?: string | null;
  startedAt: string;
  endedAt?: string | null;
};

type ApproverCandidate = { userId: number; roles: ApproverRole[] };

const isLeadRoleInEffect = (role: ApproverRole, now: Date) =>
  role.roleCode === "DesignLead" &&
  new Date(role.startedAt) <= now &&
  (!role.endedAt || new Date(role.endedAt) > now) &&
  (role.scope === "Project" ||
    role.scope === "Discipline" ||
    (role.scope === "Module" && role.scopeValue === "Design"));

export const canApproveDesignTask = (
  member: ApproverCandidate,
  dossierDesignLeadUserId: number | null | undefined,
  now: Date = new Date(),
) =>
  member.userId === dossierDesignLeadUserId ||
  member.roles.some((role) => isLeadRoleInEffect(role, now));
