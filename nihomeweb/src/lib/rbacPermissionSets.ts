// A permission set is what the /admin/roles screen edits and saves as one unit.
// Most roles have one set. A role that grants by department (DEPT_HEAD) has
// one set per role group, saved with ?roleGroupId=. No alias imports here, so
// node:test can load this file directly.

export interface PermissionSetRole {
  id: number;
  grantsByDepartment?: boolean;
}

export interface PermissionSetGroup {
  id: number;
  sortOrder: number;
}

export interface PermissionSet<R extends PermissionSetRole, G extends PermissionSetGroup> {
  key: string;
  role: R;
  group: G | null;
}

export type SetMap = Record<string, Set<string>>;

export function permissionSetKey(roleId: number, groupId: number | null): string {
  return groupId === null ? String(roleId) : `${roleId}:${groupId}`;
}

export function buildPermissionSets<R extends PermissionSetRole, G extends PermissionSetGroup>(
  roles: readonly R[],
  groups: readonly G[],
): PermissionSet<R, G>[] {
  const ordered = groups.slice().sort((a, b) => a.sortOrder - b.sortOrder || a.id - b.id);
  return roles.flatMap((role) =>
    role.grantsByDepartment
      ? ordered.map((group) => ({ key: permissionSetKey(role.id, group.id), role, group }))
      : [{ key: permissionSetKey(role.id, null), role, group: null }],
  );
}

function setsEqual(a: Set<string>, b: Set<string>) {
  if (a.size !== b.size) return false;
  for (const v of a) if (!b.has(v)) return false;
  return true;
}

// Fresh server data replaces a draft only when the draft is still untouched,
// so unsaved edits on one set survive a reload of another. `liveKeys` are the
// sets that exist now: a draft for a set still loading (a copy into a new
// department) is kept, and a draft for a deleted department is dropped.
export function reconcileDrafts(
  prevServer: SetMap,
  server: SetMap,
  draft: SetMap,
  liveKeys: Iterable<string>,
): SetMap {
  const next: SetMap = {};
  for (const key of liveKeys) {
    const current = draft[key];
    const loaded = server[key];
    const prev = prevServer[key];
    if (!loaded) {
      if (current) next[key] = current;
    } else {
      next[key] = !current || (prev && setsEqual(current, prev)) ? new Set(loaded) : current;
    }
  }
  return next;
}

// Copying a template only fills the draft. Nothing links the copy to its
// template afterwards, and nothing is saved until Admin presses Save.
export function copyIntoDraft(draft: SetMap, key: string, template: Set<string>): SetMap {
  return { ...draft, [key]: new Set(template) };
}
