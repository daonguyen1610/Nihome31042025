import { execSql } from "./fixtures/db";

const BACKUP = "e2e_two_factor_grants";
const GRANTS =
  "role_permissions rp JOIN permissions p ON p.Id = rp.PermissionId " +
  "WHERE p.Module = 'security.two-factor'";

/**
 * Specs sign the seeded accounts in with a password only, so the isolated test database drops
 * the two-factor requirement for the run and gets it back afterwards. A backup left by a killed
 * run is kept and restored by the next one. Without E2E_SQL_CONTAINER nothing changes, and
 * those logins fail with a message saying why.
 */
export default function globalSetup(): (() => void) | undefined {
  if (!process.env.E2E_SQL_CONTAINER) return;
  execSql(
    `IF OBJECT_ID('${BACKUP}') IS NULL ` +
      `SELECT rp.RoleId, rp.PermissionId, rp.RoleGroupId INTO ${BACKUP} FROM ${GRANTS}; ` +
      `DELETE rp FROM ${GRANTS}`,
  );
  return () => {
    execSql(
      "INSERT INTO role_permissions (RoleId, PermissionId, RoleGroupId, CreatedAt) " +
        `SELECT b.RoleId, b.PermissionId, b.RoleGroupId, SYSUTCDATETIME() FROM ${BACKUP} b ` +
        "WHERE NOT EXISTS (SELECT 1 FROM role_permissions rp WHERE rp.RoleId = b.RoleId " +
        `AND rp.PermissionId = b.PermissionId); DROP TABLE ${BACKUP}`,
    );
  };
}
