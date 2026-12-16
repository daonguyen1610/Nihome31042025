import { Link } from "react-router-dom";
import { Link2 } from "lucide-react";
import ContractSourceLeads from "@/components/admin/ContractSourceLeads";
import { ProjectSiteDetails } from "@/components/admin/ProjectSiteDetails";
import { useI18n } from "@/lib/i18n";
import { formatMoney } from "@/lib/displaySettings";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { PersonChip } from "@/components/admin/PersonChip";
import { type ContractResponse } from "@/services/adminApi";
import { formatDate } from "./contractDetailShared";

export interface InfoTabProps {
  contract: ContractResponse;
  onEnsureDesignProject?: () => void;
  ensuringDesignProject: boolean;
  canViewDesignProject: boolean;
  canViewLeads: boolean;
  canViewTender: boolean;
  /** Set when the caller may attach an approved quote to this contract. */
  onLinkQuote?: () => void;
}

export const InfoTab = ({
  contract,
  onEnsureDesignProject,
  ensuringDesignProject,
  canViewDesignProject,
  canViewLeads,
  canViewTender,
  onLinkQuote,
}: InfoTabProps) => {
  const { t } = useI18n();

  const isDownstream = contract.direction === "Downstream";
  const rows: [string, React.ReactNode][] = [
    [
      t("contracts.field.number"),
      <span
        key="num"
        className={`inline-flex items-center rounded-md border px-2 py-0.5 font-mono text-xs font-semibold ${
          isDownstream
            ? "border-amber-200/90 bg-amber-50/90 text-amber-800"
            : "border-blue-200/90 bg-blue-50/90 text-blue-700"
        }`}
      >
        {contract.contractNumber}
      </span>,
    ],
    [t("contracts.field.customer"), contract.customerName ?? "—"],
    [
      t("contracts.field.operationalProject"),
      contract.operationalProjectId ? (
        <Link
          className="inline-flex flex-wrap items-center gap-1.5 text-foreground hover:text-blue-700"
          to={`/admin/operational-projects/${contract.operationalProjectId}`}
        >
          <span className="rounded border border-blue-200/80 bg-blue-50/80 px-1.5 py-0.5 font-mono text-xs font-semibold text-blue-700">
            {contract.operationalProjectCode ?? `#${contract.operationalProjectId}`}
          </span>
          <span className="font-medium underline-offset-2 hover:underline">
            {contract.operationalProjectName ?? ""}
          </span>
        </Link>
      ) : (
        "—"
      ),
    ],
    [t("contracts.field.direction"), t(`contracts.direction.${contract.direction}`)],
    [t("contracts.field.type"), t(`contracts.type.${contract.type}`)],
    [t("contracts.field.counterparty"), contract.vendorName ?? contract.customerName ?? "—"],
    [
      t("contracts.field.owner"),
      contract.ownerName ? <PersonChip name={contract.ownerName} size="xs" /> : "—",
    ],
    [t("contracts.field.status"), t(`contracts.status.${contract.status}`)],
    [
      t("contracts.field.signedDate"),
      <span key="signed" className="font-mono text-xs tabular-nums">
        {formatDate(contract.signedDate)}
      </span>,
    ],
    [
      t("contracts.field.startDate"),
      <span key="start" className="font-mono text-xs tabular-nums">
        {formatDate(contract.startDate)}
      </span>,
    ],
    [
      t("contracts.field.endDate"),
      <span key="end" className="font-mono text-xs tabular-nums">
        {formatDate(contract.endDate)}
      </span>,
    ],
    [
      t("contracts.field.value"),
      <span key="val" className="font-mono font-bold tabular-nums text-blue-700">
        {formatMoney(contract.value, contract.currency)}
      </span>,
    ],
  ];
  // Quyết toán / Thanh lý (PRD v2) show once the contract reached them.
  if (contract.status === "Settled" || contract.status === "Liquidated") {
    rows.push(
      [
        t("contracts.field.settledDate"),
        <span key="settled" className="font-mono text-xs tabular-nums">
          {formatDate(contract.settledDate)}
        </span>,
      ],
      [
        t("contracts.field.settlementValue"),
        contract.settlementValue == null ? (
          "—"
        ) : (
          <span key="sval" className="font-mono font-bold tabular-nums text-emerald-700">
            {formatMoney(contract.settlementValue, contract.currency)}
          </span>
        ),
      ],
    );
  }
  if (contract.status === "Liquidated") {
    rows.push([
      t("contracts.field.liquidatedDate"),
      <span key="liq" className="font-mono text-xs tabular-nums">
        {formatDate(contract.liquidatedDate)}
      </span>,
    ]);
  }

  return (
    <div className="space-y-4">
      {contract.opportunityStage === "Lost" && (
        <div
          role="alert"
          className="rounded-xl border border-warning/40 bg-warning-soft px-4 py-2.5 text-sm font-medium text-warning-strong"
        >
          {t("contracts.detail.lostOpportunityWarning")}
        </div>
      )}
      <div className="erp-surface rounded-xl border border-border bg-card p-5">
        <dl className="grid gap-2.5 sm:grid-cols-2">
          {rows.map(([label, value]) => (
            <div
              key={label}
              className="min-w-0 rounded-lg border border-border/60 bg-workspace/40 px-3 py-2"
            >
              <dt className="text-[11px] font-medium uppercase tracking-[0.04em] text-muted-foreground">
                {label}
              </dt>
              <dd className="mt-1 text-sm font-medium text-foreground">{value}</dd>
            </div>
          ))}
        </dl>
      </div>

      {contract.operationalProjectId != null && contract.projectSite && (
        <ProjectSiteDetails
          site={contract.projectSite}
          projectHref={`/admin/operational-projects/${contract.operationalProjectId}`}
          className=""
          testId="contract-project-site"
        />
      )}

      {contract.direction === "Upstream" ||
      contract.quoteId != null ||
      contract.opportunityId != null ||
      onLinkQuote ? (
        <div className="erp-surface rounded-xl border border-border bg-card p-5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
              {t("contracts.source.title")}
            </div>
            {onLinkQuote && contract.quoteId == null && (
              <Button
                size="sm"
                variant="outline"
                data-testid="contract-link-quote"
                onClick={onLinkQuote}
              >
                <Link2 className="mr-1.5 h-4 w-4" />
                {t("quoteLink.fromContract.action")}
              </Button>
            )}
          </div>
          <dl className="mt-2 grid gap-3 sm:grid-cols-2">
            {contract.quoteId != null ? (
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("contracts.field.sourceQuote")}
                </dt>
                <dd className="mt-0.5 text-sm">
                  <Link className="underline" to={`/admin/quotes/${contract.quoteId}`}>
                    {contract.quoteCode ?? `#${contract.quoteId}`}
                  </Link>
                </dd>
              </div>
            ) : null}
            {contract.opportunityId != null ? (
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("contracts.field.sourceOpportunity")}
                </dt>
                <dd className="mt-0.5 text-sm">
                  <Link className="underline" to={`/admin/opportunities/${contract.opportunityId}`}>
                    {contract.opportunityTitle ?? `#${contract.opportunityId}`}
                  </Link>
                </dd>
              </div>
            ) : null}
            {contract.sourceTenderId != null ? (
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("contracts.field.sourceTender")}
                </dt>
                <dd className="mt-0.5 break-words text-sm">
                  {canViewTender ? (
                    <Link className="underline" to={`/admin/tenders/${contract.sourceTenderId}`}>
                      {contract.sourceTenderCode ??
                        contract.sourceTenderName ??
                        `#${contract.sourceTenderId}`}
                    </Link>
                  ) : (
                    <span>
                      {contract.sourceTenderCode ??
                        contract.sourceTenderName ??
                        `#${contract.sourceTenderId}`}
                    </span>
                  )}
                  {contract.sourceTenderCode && contract.sourceTenderName ? (
                    <span className="ml-1 text-muted-foreground">
                      · {contract.sourceTenderName}
                    </span>
                  ) : null}
                </dd>
              </div>
            ) : null}
          </dl>
          {contract.direction === "Upstream" && canViewLeads && (
            <ContractSourceLeads contract={contract} />
          )}
        </div>
      ) : null}

      <div className="erp-surface rounded-xl border border-border bg-card p-5">
        <div className="text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
          {t("contracts.designProject.title")}
        </div>
        {contract.designProjectId != null ? (
          <div className="mt-2.5 flex flex-wrap items-center gap-x-3 gap-y-1.5">
            {canViewDesignProject ? (
              <Link
                className="inline-flex flex-wrap items-center gap-2 text-sm font-semibold text-foreground hover:text-violet-700"
                to={`/admin/design-projects/${contract.designProjectId}`}
              >
                <span className="rounded border border-violet-200/80 bg-violet-50/80 px-1.5 py-0.5 font-mono text-xs font-semibold text-violet-700">
                  {contract.designProjectCode}
                </span>
                <span className="underline-offset-2 hover:underline">
                  {contract.designProjectName}
                </span>
              </Link>
            ) : (
              <span className="inline-flex flex-wrap items-center gap-2 text-sm font-semibold text-foreground">
                <span className="rounded border border-violet-200/80 bg-violet-50/80 px-1.5 py-0.5 font-mono text-xs font-semibold text-violet-700">
                  {contract.designProjectCode}
                </span>
                <span>{contract.designProjectName}</span>
              </span>
            )}
            {contract.designProjectCurrentStage ? (
              <Badge variant="outline">
                {t(`designProjects.stage.${contract.designProjectCurrentStage}`)}
              </Badge>
            ) : null}
          </div>
        ) : contract.status === "InProgress" ? (
          <div className="mt-2 space-y-2">
            <p className="text-sm text-muted-foreground">{t("contracts.designProject.missing")}</p>
            {onEnsureDesignProject ? (
              <Button size="sm" onClick={onEnsureDesignProject} disabled={ensuringDesignProject}>
                {ensuringDesignProject ? "…" : t("contracts.designProject.create")}
              </Button>
            ) : null}
          </div>
        ) : (
          <p className="mt-2 text-sm text-muted-foreground">
            {t("contracts.designProject.pending")}
          </p>
        )}
      </div>

      {contract.warrantyMonths != null ? (
        <div className="erp-surface rounded-xl border border-border bg-card p-5">
          <div className="text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
            {t("contracts.field.warrantyMonths")}
          </div>
          <p className="mt-2 font-mono text-sm font-semibold text-foreground">
            {t("contracts.field.warrantyMonths.value", { months: contract.warrantyMonths })}
          </p>
        </div>
      ) : null}
      {contract.scopeOfWork ? (
        <div className="erp-surface rounded-xl border border-border bg-card p-5">
          <div className="text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
            {t("contracts.field.scope")}
          </div>
          <p className="mt-2 whitespace-pre-wrap text-sm leading-relaxed text-foreground">
            {contract.scopeOfWork}
          </p>
        </div>
      ) : null}
      {contract.note ? (
        <div className="erp-surface rounded-xl border border-border bg-card p-5">
          <div className="text-xs font-semibold uppercase tracking-[0.06em] text-muted-foreground">
            {t("contracts.field.note")}
          </div>
          <p className="mt-2 whitespace-pre-wrap text-sm leading-relaxed text-foreground">
            {contract.note}
          </p>
        </div>
      ) : null}
    </div>
  );
};
