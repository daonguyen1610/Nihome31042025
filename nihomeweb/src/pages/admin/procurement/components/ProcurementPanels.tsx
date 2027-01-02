import { ControlCode } from "./ControlRecord";
import { BoqUsageIndicator } from "@/components/admin/BoqUsageIndicator";
import { WaitingForVariationBadge } from "@/components/admin/WaitingForVariationBadge";
import { type ReactNode } from "react";
import { Eye, PackageCheck, PackageMinus, Plus, Star } from "lucide-react";
import { Link } from "react-router-dom";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { PersonChip } from "@/components/admin/PersonChip";
import { boqTotalText } from "@/lib/boqWorkbook";
import { RegisterPanel } from "@/components/admin/RegisterTable";
import { InfoTip } from "@/components/ui/info-tip";
import {
  type MaterialRequestResponse,
  type ProcurementContractLineResponse,
  type ProjectBoqRevisionListItemResponse,
  type VendorRatingResponse,
  type WarehouseIssueResponse,
  type WarehouseReceiptResponse,
} from "@/services/adminApi";
import {
  PanelHeader,
  Empty,
  TableShell,
  Table,
  RecordActions,
  MobileList,
  MobileCard,
  Datum,
  ActionButton,
} from "./procurementShared";
import { Translate } from "./procurementValues";
import { formatDate, formatMoney } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

// FR-045: an approver can decide from this list, so the row says what the total leaves out.
const UnpricedCount = ({ count, t }: { count?: number; t: Translate }) =>
  count ? (
    <span className="block font-sans text-xs font-normal text-warning-strong">
      {t("boqWorkbook.tab.missing", { count: groupNumber(count) })}
    </span>
  ) : null;

export const BoqPanel = ({
  rows,
  canManage,
  canApprove,
  status,
  t,
  onSubmit,
  onDecision,
  busy,
}: {
  rows: ProjectBoqRevisionListItemResponse[];
  canManage: boolean;
  canApprove: boolean;
  status: (value: string) => ReactNode;
  t: Translate;
  onSubmit: (row: ProjectBoqRevisionListItemResponse) => void;
  onDecision: (row: ProjectBoqRevisionListItemResponse, approved: boolean) => void;
  busy: boolean;
}) => (
  <>
    {rows.length === 0 ? (
      <Empty>{t("procurement.boq.empty")}</Empty>
    ) : (
      <>
        <TableShell>
          <Table
            headers={[
              t("procurement.field.revision"),
              t("procurement.field.status"),
              t("procurement.field.lines"),
              t("procurement.field.total"),
              t("procurement.field.preparedBy"),
              t("procurement.field.actions"),
            ]}
          >
            <>
              {rows.map((row) => (
                <tr className="transition-colors hover:bg-info-soft" key={row.id}>
                  <td className="px-3.5 py-3 font-medium">
                    <ControlCode code={`R${row.revisionNumber}`} />
                    {row.isFinal && (
                      <Badge className="ml-2" variant="secondary">
                        {t("procurement.boq.final")}
                      </Badge>
                    )}
                  </td>
                  <td className="px-3.5 py-3">{status(row.status)}</td>
                  <td className="px-3.5 py-3 font-mono tabular-nums">
                    {groupNumber(row.lineCount)}
                  </td>
                  <td className="px-3.5 py-3 font-mono font-semibold tabular-nums text-foreground">
                    {boqTotalText(
                      row.lineCount,
                      row.costTotal,
                      t("boqWorkbook.totalNotEntered"),
                      (total) => formatMoney(total, row.currency),
                    )}
                    <UnpricedCount count={row.unpricedConfirmCount} t={t} />
                  </td>
                  <td className="px-3.5 py-3">
                    {row.preparedByName ? (
                      <PersonChip name={row.preparedByName} size="xs" />
                    ) : (
                      `#${row.preparedByUserId}`
                    )}
                  </td>
                  <td className="px-3.5 py-3">
                    <div className="flex flex-wrap gap-2">
                      <Button asChild variant="outline" size="sm">
                        <Link
                          to={`/admin/procurement-control/projects/${row.operationalProjectId}/boq/${row.id}`}
                        >
                          <Eye className="mr-2 h-4 w-4" />
                          {t("procurement.action.view")}
                        </Link>
                      </Button>
                      <RecordActions
                        statusValue={row.status}
                        canManage={canManage}
                        canApprove={canApprove}
                        busy={busy}
                        t={t}
                        onSubmit={() => onSubmit(row)}
                        onDecision={(approved) => onDecision(row, approved)}
                        allowRejectedSubmit
                      />
                    </div>
                  </td>
                </tr>
              ))}
            </>
          </Table>
        </TableShell>
        <MobileList>
          {rows.map((row) => (
            <MobileCard
              key={row.id}
              title={`R${row.revisionNumber}`}
              badge={status(row.status)}
              actions={
                <>
                  <Button asChild variant="outline" size="sm">
                    <Link
                      to={`/admin/procurement-control/projects/${row.operationalProjectId}/boq/${row.id}`}
                    >
                      <Eye className="mr-2 h-4 w-4" />
                      {t("procurement.action.view")}
                    </Link>
                  </Button>
                  <RecordActions
                    statusValue={row.status}
                    canManage={canManage}
                    canApprove={canApprove}
                    busy={busy}
                    t={t}
                    onSubmit={() => onSubmit(row)}
                    onDecision={(approved) => onDecision(row, approved)}
                    allowRejectedSubmit
                  />
                </>
              }
            >
              <Datum label={t("procurement.field.lines")}>{groupNumber(row.lineCount)}</Datum>
              <Datum label={t("procurement.field.total")}>
                {boqTotalText(
                  row.lineCount,
                  row.costTotal,
                  t("boqWorkbook.totalNotEntered"),
                  (total) => formatMoney(total, row.currency),
                )}
                <UnpricedCount count={row.unpricedConfirmCount} t={t} />
              </Datum>
              <Datum label={t("procurement.field.preparedBy")}>
                {row.preparedByName ?? `#${row.preparedByUserId}`}
              </Datum>
              <Datum label={t("procurement.field.revision")}>
                {row.isFinal ? t("procurement.boq.final") : `R${row.revisionNumber}`}
              </Datum>
            </MobileCard>
          ))}
        </MobileList>
      </>
    )}
  </>
);

export function RequestSource({
  row,
  t,
}: {
  row: Pick<
    MaterialRequestResponse,
    "operationalProjectId" | "fromSiteProposal" | "siteProposalId" | "siteProposalCode"
  >;
  t: Translate;
}) {
  return (
    <>
      {t(
        row.fromSiteProposal
          ? "procurement.request.sourceProposal"
          : "procurement.request.sourceDirect",
      )}
      {row.siteProposalId && row.siteProposalCode && (
        <Link
          className="ml-1 underline"
          to={`/admin/construction/bch/resource-requests?projectId=${row.operationalProjectId}&resourceId=${row.siteProposalId}`}
        >
          {row.siteProposalCode}
        </Link>
      )}
    </>
  );
}

export const RequestPanel = ({
  rows,
  canManage,
  canApprove,
  status,
  number,
  formatDate,
  t,
  onSubmit,
  onDecision,
  busy,
  hasApprovedBoq,
  currentUserId,
}: {
  rows: MaterialRequestResponse[];
  canManage: boolean;
  canApprove: boolean;
  status: (value: string) => ReactNode;
  number: Intl.NumberFormat;
  formatDate: (value?: string | null) => string;
  t: Translate;
  onSubmit: (row: MaterialRequestResponse) => void;
  onDecision: (row: MaterialRequestResponse, approved: boolean) => void;
  busy: boolean;
  hasApprovedBoq: boolean;
  currentUserId?: number;
}) => (
  <>
    {!hasApprovedBoq && (
      <p className="border-b border-border/80 bg-warning-soft px-4 py-2.5 text-sm text-warning-strong">
        {t("procurement.request.requiresBoq")}
      </p>
    )}
    {rows.length === 0 ? (
      <Empty>{t("procurement.request.empty")}</Empty>
    ) : (
      <>
        <TableShell>
          <Table
            headers={[
              t("procurement.field.code"),
              t("procurement.field.status"),
              t("procurement.field.requiredAt"),
              t("procurement.field.owner"),
              t("procurement.field.lines"),
              t("procurement.field.actions"),
            ]}
          >
            <>
              {rows.map((row) => (
                <tr className="border-b last:border-0 hover:bg-workspace" key={row.id}>
                  <td className="px-3 py-3 font-medium">
                    <ControlCode code={row.code} />
                    <p className="mt-1 text-xs font-normal text-muted-foreground">
                      {t("procurement.field.requester")}:{" "}
                      {row.siteRequesterName ?? `#${row.siteRequesterUserId}`}
                    </p>
                    <p className="mt-1 text-xs font-normal text-muted-foreground">
                      <RequestSource row={row} t={t} />
                    </p>
                  </td>
                  <td className="px-3 py-3">
                    <div className="flex flex-wrap items-center gap-2">
                      {status(row.status)}
                      {row.waitingForVariation && (
                        <WaitingForVariationBadge sourceCode={row.waitingSourceCode} />
                      )}
                    </div>
                  </td>
                  <td className="px-3 py-3">{formatDate(row.requiredAt)}</td>
                  <td className="space-y-1.5 px-3 py-3">
                    {[
                      [
                        t("procurement.field.responsibleSite"),
                        row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`,
                      ],
                      [
                        t("procurement.field.procurementOwner"),
                        row.assignedProcurementUserName ?? `#${row.assignedProcurementUserId}`,
                      ],
                    ].map(([label, name]) => (
                      <p key={label}>
                        <span className="block text-xs text-muted-foreground">{label}</span>
                        {name}
                      </p>
                    ))}
                  </td>
                  <td className="px-3 py-3">
                    <div className="space-y-1">
                      {row.lines.map((line) => (
                        <p key={line.id}>
                          <span className="font-medium">{line.itemCode}</span>:{" "}
                          {number.format(line.requestedQuantity)} {line.unit}
                          <span className="block text-xs text-muted-foreground">
                            {t("procurement.field.receivedQuantity")}:{" "}
                            {number.format(line.receivedQuantity)} ·{" "}
                            {t("procurement.field.boqRemainingQuantity")}:{" "}
                            {number.format(line.boqRemainingQuantity)}
                          </span>
                          <BoqUsageIndicator level={line.boqUsageLevel} />
                        </p>
                      ))}
                    </div>
                  </td>
                  <td className="px-3 py-3">
                    <div className="flex flex-wrap gap-2">
                      <Button asChild variant="outline" size="sm">
                        <Link
                          to={`/admin/procurement-control/projects/${row.operationalProjectId}/material-requests/${row.id}`}
                        >
                          <Eye className="mr-2 h-4 w-4" />
                          {t("procurement.action.view")}
                        </Link>
                      </Button>
                      <RecordActions
                        statusValue={row.status}
                        canManage={canManage && row.siteRequesterUserId === currentUserId}
                        canApprove={canApprove}
                        busy={busy}
                        t={t}
                        onSubmit={() => onSubmit(row)}
                        onDecision={(approved) => onDecision(row, approved)}
                      />
                    </div>
                  </td>
                </tr>
              ))}
            </>
          </Table>
        </TableShell>
        <MobileList>
          {rows.map((row) => (
            <MobileCard
              key={row.id}
              title={row.code}
              badge={
                <div className="flex flex-wrap justify-end gap-2">
                  {status(row.status)}
                  {row.waitingForVariation && (
                    <WaitingForVariationBadge sourceCode={row.waitingSourceCode} />
                  )}
                </div>
              }
              actions={
                <>
                  <Button asChild variant="outline" size="sm">
                    <Link
                      to={`/admin/procurement-control/projects/${row.operationalProjectId}/material-requests/${row.id}`}
                    >
                      <Eye className="mr-2 h-4 w-4" />
                      {t("procurement.action.view")}
                    </Link>
                  </Button>
                  <RecordActions
                    statusValue={row.status}
                    canManage={canManage && row.siteRequesterUserId === currentUserId}
                    canApprove={canApprove}
                    busy={busy}
                    t={t}
                    onSubmit={() => onSubmit(row)}
                    onDecision={(approved) => onDecision(row, approved)}
                  />
                </>
              }
            >
              <Datum label={t("procurement.request.source")}>
                <RequestSource row={row} t={t} />
              </Datum>
              <Datum label={t("procurement.field.requiredAt")}>{formatDate(row.requiredAt)}</Datum>
              <Datum label={t("procurement.field.requester")}>
                {row.siteRequesterName ?? `#${row.siteRequesterUserId}`}
              </Datum>
              <Datum label={t("procurement.field.responsibleSite")}>
                {row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`}
              </Datum>
              <Datum label={t("procurement.field.procurementOwner")}>
                {row.assignedProcurementUserName ?? `#${row.assignedProcurementUserId}`}
              </Datum>
              <Datum label={t("procurement.field.lines")}>
                <span className="space-y-1">
                  {row.lines.map((line) => (
                    <span key={line.id} className="block">
                      {line.itemCode}: {number.format(line.requestedQuantity)} {line.unit} ·{" "}
                      {t("procurement.field.receivedQuantity")}:{" "}
                      {number.format(line.receivedQuantity)} ·{" "}
                      {t("procurement.field.boqRemainingQuantity")}:{" "}
                      {number.format(line.boqRemainingQuantity)}
                      <BoqUsageIndicator level={line.boqUsageLevel} />
                      {line.siteLocation && (
                        <span className="block">
                          {t("construction.resource.lineLocation")}: {line.siteLocation}
                        </span>
                      )}
                      {line.siteNote && (
                        <span className="block">
                          {t("construction.resource.lineNote")}: {line.siteNote}
                        </span>
                      )}
                    </span>
                  ))}
                </span>
              </Datum>
            </MobileCard>
          ))}
        </MobileList>
      </>
    )}
  </>
);

export const ContractLinesPanel = ({
  rows,
  canManage,
  money,
  number,
  t,
  onCreate,
  hasDependencies,
}: {
  rows: ProcurementContractLineResponse[];
  canManage: boolean;
  money: Intl.NumberFormat;
  number: Intl.NumberFormat;
  t: Translate;
  onCreate: () => void;
  hasDependencies: boolean;
}) => (
  <RegisterPanel
    note={
      <>
        <h2 className="flex items-center gap-2 text-base font-semibold text-foreground">
          {t("procurement.contractLine.title")}
          <InfoTip>{t("procurement.contractLine.description")}</InfoTip>
        </h2>
        {!hasDependencies && (
          <p className="text-warning-strong">{t("procurement.contractLine.requiresData")}</p>
        )}
      </>
    }
    actions={
      canManage && (
        <Button onClick={onCreate} disabled={!hasDependencies}>
          <Plus className="mr-2 h-4 w-4" />
          {t("procurement.contractLine.create")}
        </Button>
      )
    }
  >
    {rows.length === 0 ? (
      <Empty>{t("procurement.contractLine.empty")}</Empty>
    ) : (
      <>
        <TableShell>
          <Table
            headers={[
              t("procurement.field.contract"),
              t("procurement.field.item"),
              t("procurement.field.owner"),
              t("procurement.field.quantity"),
              t("procurement.field.budgetPrice"),
              t("procurement.field.negotiatedPrice"),
            ]}
          >
            <>
              {rows.map((row) => (
                <tr className="border-b" key={row.id}>
                  <td className="px-3 py-3 font-medium">{row.contractNumber}</td>
                  <td className="px-3 py-3">{row.itemCode}</td>
                  <td className="px-3 py-3">
                    {row.procurementOwnerName ?? `#${row.procurementOwnerUserId}`}
                  </td>
                  <td className="px-3 py-3">{number.format(row.quantity)}</td>
                  <td className="px-3 py-3">{money.format(row.budgetUnitPrice)}</td>
                  <td className="px-3 py-3">{money.format(row.negotiatedUnitPrice)}</td>
                </tr>
              ))}
            </>
          </Table>
        </TableShell>
        <MobileList>
          {rows.map((row) => (
            <MobileCard key={row.id} title={`${row.contractNumber} · ${row.itemCode}`}>
              <Datum label={t("procurement.field.owner")}>
                {row.procurementOwnerName ?? `#${row.procurementOwnerUserId}`}
              </Datum>
              <Datum label={t("procurement.field.quantity")}>{number.format(row.quantity)}</Datum>
              <Datum label={t("procurement.field.budgetPrice")}>
                {money.format(row.budgetUnitPrice)}
              </Datum>
              <Datum label={t("procurement.field.negotiatedPrice")}>
                {money.format(row.negotiatedUnitPrice)}
              </Datum>
            </MobileCard>
          ))}
        </MobileList>
      </>
    )}
  </RegisterPanel>
);

export const WarehousePanel = ({
  receipts,
  issues,
  canPost,
  status,
  number,
  formatDate,
  t,
  onCreateReceipt,
  onCreateIssue,
  onPostReceipt,
  onPostIssue,
  busy,
  canCreateReceipt,
  canCreateIssue,
}: {
  receipts: WarehouseReceiptResponse[];
  issues: WarehouseIssueResponse[];
  canPost: boolean;
  status: (value: string) => ReactNode;
  number: Intl.NumberFormat;
  formatDate: (value?: string | null) => string;
  t: Translate;
  onCreateReceipt: () => void;
  onCreateIssue: () => void;
  onPostReceipt: (row: WarehouseReceiptResponse) => void;
  onPostIssue: (row: WarehouseIssueResponse) => void;
  busy: boolean;
  canCreateReceipt: boolean;
  canCreateIssue: boolean;
}) => (
  <section className="space-y-7">
    <div>
      <PanelHeader
        title={t("procurement.receipt.title")}
        description={t("procurement.receipt.description")}
        action={
          canPost && (
            <Button onClick={onCreateReceipt} disabled={!canCreateReceipt}>
              <PackageCheck className="mr-2 h-4 w-4" />
              {t("procurement.receipt.create")}
            </Button>
          )
        }
      />
      {receipts.length === 0 ? (
        <Empty>{t("procurement.receipt.empty")}</Empty>
      ) : (
        <>
          <TableShell>
            <Table
              headers={[
                t("procurement.field.code"),
                t("procurement.field.status"),
                t("procurement.field.inspectedAt"),
                t("procurement.field.lines"),
                t("procurement.field.actions"),
              ]}
            >
              <>
                {receipts.map((row) => (
                  <tr className="border-b" key={row.id}>
                    <td className="px-3 py-3 font-medium">{row.code}</td>
                    <td className="px-3 py-3">{status(row.status)}</td>
                    <td className="px-3 py-3">{formatDate(row.inspectedAt)}</td>
                    <td className="px-3 py-3">
                      {row.lines
                        .map((line) => `${line.itemCode}: ${number.format(line.receivedQuantity)}`)
                        .join(", ")}
                    </td>
                    <td className="px-3 py-3">
                      {canPost && row.status === "Draft" && (
                        <ActionButton
                          onClick={() => onPostReceipt(row)}
                          disabled={busy}
                          icon={<PackageCheck className="mr-2 h-4 w-4" />}
                        >
                          {t("procurement.action.post")}
                        </ActionButton>
                      )}
                    </td>
                  </tr>
                ))}
              </>
            </Table>
          </TableShell>
          <MobileList>
            {receipts.map((row) => (
              <MobileCard
                key={row.id}
                title={row.code}
                badge={status(row.status)}
                actions={
                  canPost && row.status === "Draft" ? (
                    <ActionButton
                      onClick={() => onPostReceipt(row)}
                      disabled={busy}
                      icon={<PackageCheck className="mr-2 h-4 w-4" />}
                    >
                      {t("procurement.action.post")}
                    </ActionButton>
                  ) : undefined
                }
              >
                <Datum label={t("procurement.field.inspectedAt")}>
                  {formatDate(row.inspectedAt)}
                </Datum>
                <Datum label={t("procurement.field.lines")}>{groupNumber(row.lines.length)}</Datum>
              </MobileCard>
            ))}
          </MobileList>
        </>
      )}
    </div>
    <div className="border-t pt-6">
      <PanelHeader
        title={t("procurement.issue.title")}
        description={t("procurement.issue.description")}
        action={
          canPost && (
            <Button onClick={onCreateIssue} disabled={!canCreateIssue}>
              <PackageMinus className="mr-2 h-4 w-4" />
              {t("procurement.issue.create")}
            </Button>
          )
        }
      />
      {issues.length === 0 ? (
        <Empty>{t("procurement.issue.empty")}</Empty>
      ) : (
        <>
          <TableShell>
            <Table
              headers={[
                t("procurement.field.code"),
                t("procurement.field.status"),
                t("procurement.field.issuedAt"),
                t("procurement.field.responsibleSite"),
                t("procurement.field.workItem"),
                t("procurement.field.lines"),
                t("procurement.field.actions"),
              ]}
            >
              <>
                {issues.map((row) => (
                  <tr className="border-b" key={row.id}>
                    <td className="px-3 py-3 font-medium">{row.code}</td>
                    <td className="px-3 py-3">{status(row.status)}</td>
                    <td className="px-3 py-3">{formatDate(row.issuedAt)}</td>
                    <td className="px-3 py-3">
                      {row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`}
                    </td>
                    <td className="px-3 py-3">{row.workItemCode ?? "—"}</td>
                    <td className="px-3 py-3">
                      {row.lines
                        .map((line) => `${line.itemCode}: ${number.format(line.issuedQuantity)}`)
                        .join(", ")}
                    </td>
                    <td className="px-3 py-3">
                      {canPost && row.status === "Draft" && (
                        <ActionButton
                          onClick={() => onPostIssue(row)}
                          disabled={busy}
                          icon={<PackageMinus className="mr-2 h-4 w-4" />}
                        >
                          {t("procurement.action.post")}
                        </ActionButton>
                      )}
                    </td>
                  </tr>
                ))}
              </>
            </Table>
          </TableShell>
          <MobileList>
            {issues.map((row) => (
              <MobileCard
                key={row.id}
                title={row.code}
                badge={status(row.status)}
                actions={
                  canPost && row.status === "Draft" ? (
                    <ActionButton
                      onClick={() => onPostIssue(row)}
                      disabled={busy}
                      icon={<PackageMinus className="mr-2 h-4 w-4" />}
                    >
                      {t("procurement.action.post")}
                    </ActionButton>
                  ) : undefined
                }
              >
                <Datum label={t("procurement.field.issuedAt")}>{formatDate(row.issuedAt)}</Datum>
                <Datum label={t("procurement.field.responsibleSite")}>
                  {row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`}
                </Datum>
                <Datum label={t("procurement.field.workItem")}>{row.workItemCode ?? "—"}</Datum>
                <Datum label={t("procurement.field.lines")}>{groupNumber(row.lines.length)}</Datum>
              </MobileCard>
            ))}
          </MobileList>
        </>
      )}
    </div>
  </section>
);

export const RatingsPanel = ({
  rows,
  canManage,
  canApprove,
  status,
  number,
  t,
  onCreate,
  onSubmit,
  onDecision,
  busy,
  hasContracts,
}: {
  rows: VendorRatingResponse[];
  canManage: boolean;
  canApprove: boolean;
  status: (value: string) => ReactNode;
  number: Intl.NumberFormat;
  t: Translate;
  onCreate: () => void;
  onSubmit: (row: VendorRatingResponse) => void;
  onDecision: (row: VendorRatingResponse, approved: boolean) => void;
  busy: boolean;
  hasContracts: boolean;
}) => (
  <RegisterPanel
    note={
      <>
        <h2 className="flex items-center gap-2 text-base font-semibold text-foreground">
          {t("procurement.rating.title")}
          <InfoTip>{t("procurement.rating.description")}</InfoTip>
        </h2>
        {!hasContracts && (
          <p className="text-warning-strong">{t("procurement.rating.requiresContract")}</p>
        )}
      </>
    }
    actions={
      canManage && (
        <Button onClick={onCreate} disabled={!hasContracts}>
          <Star className="mr-2 h-4 w-4" />
          {t("procurement.rating.create")}
        </Button>
      )
    }
  >
    {rows.length === 0 ? (
      <Empty>{t("procurement.rating.empty")}</Empty>
    ) : (
      <>
        <TableShell>
          <Table
            headers={[
              t("procurement.field.vendor"),
              t("procurement.field.contract"),
              t("procurement.field.version"),
              t("procurement.field.status"),
              t("procurement.field.overallScore"),
              t("procurement.field.owner"),
              t("procurement.field.actions"),
            ]}
          >
            <>
              {rows.map((row) => (
                <tr className="border-b" key={row.id}>
                  <td className="px-3 py-3 font-medium">{row.vendorName}</td>
                  <td className="px-3 py-3">{row.contractNumber}</td>
                  <td className="px-3 py-3">v{row.versionNumber}</td>
                  <td className="px-3 py-3">{status(row.status)}</td>
                  <td className="px-3 py-3 font-semibold">{number.format(row.overallScore)}</td>
                  <td className="px-3 py-3">
                    {row.procurementOwnerName ?? `#${row.procurementOwnerUserId}`}
                  </td>
                  <td className="px-3 py-3">
                    <RecordActions
                      statusValue={row.status}
                      canManage={canManage}
                      canApprove={canApprove}
                      busy={busy}
                      t={t}
                      onSubmit={() => onSubmit(row)}
                      onDecision={(approved) => onDecision(row, approved)}
                    />
                  </td>
                </tr>
              ))}
            </>
          </Table>
        </TableShell>
        <MobileList>
          {rows.map((row) => (
            <MobileCard
              key={row.id}
              title={row.vendorName}
              badge={status(row.status)}
              actions={
                <RecordActions
                  statusValue={row.status}
                  canManage={canManage}
                  canApprove={canApprove}
                  busy={busy}
                  t={t}
                  onSubmit={() => onSubmit(row)}
                  onDecision={(approved) => onDecision(row, approved)}
                />
              }
            >
              <Datum label={t("procurement.field.contract")}>{row.contractNumber}</Datum>
              <Datum label={t("procurement.field.version")}>v{row.versionNumber}</Datum>
              <Datum label={t("procurement.field.overallScore")}>
                {number.format(row.overallScore)}
              </Datum>
              <Datum label={t("procurement.field.owner")}>
                {row.procurementOwnerName ?? `#${row.procurementOwnerUserId}`}
              </Datum>
            </MobileCard>
          ))}
        </MobileList>
      </>
    )}
  </RegisterPanel>
);
