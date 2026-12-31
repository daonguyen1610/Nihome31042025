import { Link } from "react-router-dom";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import type { SurveyListItemResponse } from "@/services/admin/types/surveys";

type Survey = Pick<
  SurveyListItemResponse,
  | "operationalProjectName"
  | "customerId"
  | "customerName"
  | "linkedOpportunityName"
  | "linkedOpportunityArchived"
>;

/** The server sends the customer id only to someone who can open the customer. */
export const CustomerName = ({ survey }: { survey: Survey }) =>
  survey.customerId ? (
    <Link
      className="underline underline-offset-2 hover:text-primary"
      to={`/admin/customers?open=${survey.customerId}`}
      onClick={(event) => event.stopPropagation()}
    >
      {survey.customerName}
    </Link>
  ) : (
    <>{survey.customerName ?? "—"}</>
  );

export const SurveyProject = ({ survey }: { survey: Survey }) => (
  <>
    <span className="block text-muted-foreground">
      <CustomerName survey={survey} />
    </span>
    <span className="block">{survey.operationalProjectName ?? "—"}</span>
    {survey.linkedOpportunityArchived && (
      <span className="block text-muted-foreground">
        {survey.linkedOpportunityName}
        <ArchivedBadge archived />
      </span>
    )}
  </>
);
