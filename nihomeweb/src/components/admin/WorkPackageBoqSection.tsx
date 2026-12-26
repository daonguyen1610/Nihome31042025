import { useUiError } from "@/hooks/useUiError";
import { useState } from "react";
import { Link } from "react-router-dom";
import {
  AlertTriangle,
  ChevronDown,
  ChevronUp,
  Download,
  FileSpreadsheet,
  FileUp,
} from "lucide-react";
import { BoqLinesPanel } from "@/components/admin/BoqLinesPanel";
import { BoqWorkbookUploadDialog } from "@/components/admin/BoqWorkbookUploadDialog";
import { StatusPill } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import { approvalTone } from "@/lib/approvalTone";
import { useToast } from "@/hooks/use-toast";
import { boqTotalText, saveBlob } from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import { formatVnd } from "@/lib/numberFormat";
import { adminApi, type WorkPackageBoqWorkbook } from "@/services/adminApi";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";

// The BOQ half of the work package's input-pricing panel: Procurement uploads the filled BOQ form
// here; the package lead approves it and it becomes the project's tender BOQ that quotes apply.
export function WorkPackageBoqSection({
  packageId,
  open,
  boqs,
  canProgress,
  leadUserName,
  onChanged,
  onSubmit,
  onDecide,
}: {
  packageId: number;
  open: boolean;
  boqs: WorkPackageBoqWorkbook[];
  canProgress: boolean;
  /** Who decides BOQs sent before the sender could choose an approver. */
  leadUserName: string;
  onChanged: () => void;
  onSubmit: (boq: WorkPackageBoqWorkbook) => void;
  onDecide: (boq: WorkPackageBoqWorkbook, approved: boolean) => void;
}) {
  const { t } = useI18n();
  const onBehalfOf = useOnBehalfDecisions();
  const uiError = useUiError();
  const { toast } = useToast();
  const [uploadOpen, setUploadOpen] = useState(false);
  // The newest BOQ (first in the list) previews without a click; `undefined` means not chosen yet.
  const [chosenId, setChosenId] = useState<number | null>();
  const openId = chosenId === undefined ? boqs[0]?.id : chosenId;

  const download = async (boq: WorkPackageBoqWorkbook) => {
    try {
      const { data } = await adminApi.downloadWorkPackageBoq(packageId, boq.id);
      saveBlob(data, boq.sourceFileName ?? `BOQ-R${boq.revisionNumber}.xlsx`);
    } catch (reason) {
      toast({ variant: "destructive", title: uiError(reason) });
    }
  };

  return (
    <div data-testid="work-package-boq">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b bg-muted/20 px-4 py-3">
        <div className="min-w-0 flex-[1_1_18rem]">
          <h3 className="text-sm font-semibold">{t("workPackages.inputPricing.boq")}</h3>
          <p className="text-sm text-muted-foreground">
            {t("workPackageBoq.hint")}{" "}
            <Link
              className="font-medium text-primary underline underline-offset-2"
              to="/admin/material-rates/boq"
            >
              {t("workPackageBoq.library")}
            </Link>
          </p>
        </div>
        {canProgress && open && (
          <Button
            size="sm"
            variant="outline"
            onClick={() => setUploadOpen(true)}
            data-testid="work-package-boq-upload"
          >
            <FileUp className="mr-2 h-4 w-4" />
            {t("boqWorkbook.upload")}
          </Button>
        )}
      </div>
      {boqs.length === 0 ? (
        <p className="p-6 text-center text-sm text-muted-foreground">{t("workPackageBoq.empty")}</p>
      ) : (
        <ul className="divide-y">
          {boqs.map((boq) => (
            <li key={boq.id} className="space-y-2 p-4" data-testid={`work-package-boq-${boq.id}`}>
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div className="min-w-0 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <FileSpreadsheet className="h-4 w-4 shrink-0 text-success-strong" />
                    <strong>R{boq.revisionNumber}</strong>
                    <StatusPill tone={approvalTone(boq.status)}>
                      {t(`procurement.status.${boq.status}`)}
                    </StatusPill>
                  </div>
                  <p className="break-all text-sm text-muted-foreground">
                    {boq.sourceFileName} · {boq.preparedByName}
                  </p>
                  <p className="text-sm text-muted-foreground">
                    {t("quotes.projectBoq.summary", {
                      lines: boq.lineCount,
                      total: boqTotalText(
                        boq.lineCount,
                        boq.total,
                        t("boqWorkbook.totalNotEntered"),
                        (total) => `${formatVnd(total)} ₫`,
                      ),
                    })}
                  </p>
                  {boq.decisionReason && (
                    <p className="text-sm text-destructive">{boq.decisionReason}</p>
                  )}
                </div>
                <div className="flex flex-wrap gap-2">
                  {boq.lineCount > 0 && (
                    <Button
                      size="sm"
                      variant="outline"
                      aria-expanded={openId === boq.id}
                      onClick={() => setChosenId(openId === boq.id ? null : boq.id)}
                      data-testid={`work-package-boq-lines-toggle-${boq.id}`}
                    >
                      {t("procurement.field.lines")}
                      {openId === boq.id ? (
                        <ChevronUp className="ml-1.5 h-4 w-4" />
                      ) : (
                        <ChevronDown className="ml-1.5 h-4 w-4" />
                      )}
                    </Button>
                  )}
                  <Button size="sm" variant="outline" onClick={() => void download(boq)}>
                    <Download className="mr-1.5 h-4 w-4" />
                    {t("boqWorkbook.downloadWorkbook")}
                  </Button>
                </div>
              </div>
              {boq.missingPriceCount > 0 && (
                <p className="flex gap-2 rounded-md bg-warning-soft p-2 text-xs text-warning-strong">
                  <AlertTriangle className="mt-0.5 h-3.5 w-3.5 shrink-0" />
                  {t("workPackageBoq.missingPrices", { count: boq.missingPriceCount })}
                </p>
              )}
              <div className="flex flex-wrap justify-end gap-2">
                {canProgress && open && ["Draft", "Rejected"].includes(boq.status) && (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={boq.missingPriceCount > 0}
                    onClick={() => onSubmit(boq)}
                    data-testid="work-package-boq-submit"
                  >
                    {t("workPackages.action.submit")}
                  </Button>
                )}
                {open &&
                  boq.status === "Submitted" &&
                  !boq.canDecide &&
                  !onBehalfOf("WorkPackageBoq", boq.id) && (
                    <span className="text-xs text-muted-foreground">
                      {t("approvalEmail.awaiting", {
                        name: boq.approvalApproverName ?? leadUserName,
                      })}
                    </span>
                  )}
                {open &&
                  boq.status === "Submitted" &&
                  (boq.canDecide || onBehalfOf("WorkPackageBoq", boq.id)) && (
                    <>
                      <OnBehalfBadge name={onBehalfOf("WorkPackageBoq", boq.id)} />
                      <Button size="sm" variant="outline" onClick={() => onDecide(boq, false)}>
                        {t("common.reject")}
                      </Button>
                      <Button
                        size="sm"
                        onClick={() => onDecide(boq, true)}
                        data-testid="work-package-boq-approve"
                      >
                        {t("common.approve")}
                      </Button>
                    </>
                  )}
              </div>
              <DelegatedDecisionHistory
                source="WorkPackageBoq"
                recordId={boq.id}
                version={boq.status}
                className="mt-1"
              />
              {/* Last, so the approval buttons are never pushed below a long list. */}
              {openId === boq.id && boq.lineCount > 0 && (
                <div data-testid="work-package-boq-lines">
                  <BoqLinesPanel
                    key={boq.id}
                    load={() => adminApi.getWorkPackageBoq(packageId, boq.id)}
                  />
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
      <BoqWorkbookUploadDialog
        target={{ kind: "workPackage", workPackageId: packageId }}
        open={uploadOpen}
        onOpenChange={setUploadOpen}
        onCreated={() => {
          setUploadOpen(false);
          toast({ title: t("boqWorkbook.created") });
          onChanged();
        }}
      />
    </div>
  );
}
