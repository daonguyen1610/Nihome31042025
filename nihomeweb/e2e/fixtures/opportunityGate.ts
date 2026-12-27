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

/** Unconvert keeps an opportunity that has an assessment, so cleanup takes the fixture one away first. */
export function clearGate1(opportunityId: number) {
  execSql(`DELETE FROM opportunity_assessments WHERE OpportunityId=${opportunityId};`);
}

/**
 * Puts the Cổng 1 assessment of an opportunity in front of its approvers: the first is current,
 * the others wait. The ids are looked up in SQL, so the steps JSON is built there too. The real
 * submit step needs a survey and site data, which a spec about the approval does not.
 */
export function pendGate1(opportunityId: number, approverPhones: string[]) {
  const steps = approverPhones.map((phone, index) => {
    // The pinned rule key of a step: its roles, "#", its role groups.
    const ruleKey = index === 0 ? "DEPT_HEAD:CRM#" : "BGD#";
    const started = index === 0 ? '"2026-12-15T01:00:00Z"' : "null";
    return (
      `'{"order":${index + 1},"name":"E2E step ${index + 1}",` +
      `"roleCode":"${ruleKey}","slaHours":24,"approverUserId":' + ` +
      `CAST((SELECT Id FROM users WHERE PhoneNumber='${phone}') AS varchar(10)) + ` +
      `',"approverName":"E2E","startedAt":${started},"decidedAt":null}'`
    );
  });
  execSql(
    `DECLARE @steps nvarchar(max) = '[' + ${steps.join(" + ',' + ")} + ']';
     DELETE FROM opportunity_assessments WHERE OpportunityId=${opportunityId};
     INSERT INTO opportunity_assessments
       (OpportunityId, Status, StepsJson, StepIndex, SubmittedByUserId, CreatedAt, UpdatedAt)
     VALUES (${opportunityId}, 'PendingApproval', @steps, 0,
       (SELECT Id FROM users WHERE PhoneNumber='0911000003'), GETUTCDATE(), GETUTCDATE());`,
  );
}
