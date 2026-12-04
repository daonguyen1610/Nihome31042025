import { execSql } from "./db";

/**
 * Records an Approved Cổng 1 assessment for an opportunity, so a spec whose subject is not the gate
 * can quote it, move it to Proposal or draw a contract from it. The real workflow needs a
 * completed survey, site data and two approvers; admin-opportunities covers it.
 */
export function passGate1(opportunityId: number) {
  execSql(
    `IF EXISTS (SELECT 1 FROM opportunity_assessments WHERE OpportunityId=${opportunityId})
       UPDATE opportunity_assessments SET Status='Approved' WHERE OpportunityId=${opportunityId};
     ELSE
       INSERT INTO opportunity_assessments (OpportunityId, Status, CreatedAt, UpdatedAt)
       VALUES (${opportunityId}, 'Approved', GETUTCDATE(), GETUTCDATE());`,
  );
}
