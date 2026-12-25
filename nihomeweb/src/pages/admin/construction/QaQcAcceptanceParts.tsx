import { useState } from "react";
import { CalendarCheck, ClipboardCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, toDateTimeLocalValue, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import type {
  ProjectDocumentResponse,
  QaQcDossierResponse,
  QaQcOwnerResultRequest,
  QaQcReviewAction,
} from "@/services/adminApi";

const RETURN_ACTIONS: QaQcReviewAction[] = ["SiteReturned", "CmReturned", "OwnerRejected"];
const isoDay = (value: string) => value.slice(0, 10);

interface OwnerActionsProps {
  row: QaQcDossierResponse;
  /** The site commander's permission; the server still checks that this person is the commander of the project. */
  canAct: boolean;
  /** In a list, where many rows offer the same step. */
  quiet?: boolean;
  documents: ProjectDocumentResponse[];
  onInvite: (invitedDate: string) => Promise<boolean>;
  onResult: (body: QaQcOwnerResultRequest) => Promise<boolean>;
}

/** Steps after the internal pass: write down the invitation, then the owner's answer. */
export function QaQcOwnerActions({
  row,
  canAct,
  quiet,
  documents,
  onInvite,
  onResult,
}: OwnerActionsProps) {
  const { t, lang } = useI18n();
  const [dialog, setDialog] = useState<"invite" | "result" | null>(null);
  const [busy, setBusy] = useState(false);
  const [date, setDate] = useState("");
  const [accepted, setAccepted] = useState("true");
  const [comment, setComment] = useState("");
  const [scan, setScan] = useState("");

  if (row.status === "OwnerAccepted")
    return (
      <p role="status" className="text-sm text-muted-foreground">
        {t("construction.qaQc.owner.locked")}
      </p>
    );
  if (row.status !== "InternallyAccepted" && row.status !== "PendingOwner") return null;

  const passedOn = row.reviews.findLast((item) => item.action === "CmApproved");
  const minInvite = passedOn ? isoDay(toDateTimeLocalValue(passedOn.at)) : undefined;
  const invited = row.ownerInvitedDate ? isoDay(row.ownerInvitedDate) : undefined;
  const closed = () => setDialog(null);
  const open = (next: "invite" | "result") => {
    setDate(todayIsoDate());
    setAccepted("true");
    setComment("");
    setScan("");
    setDialog(next);
  };
  const run = async (action: () => Promise<boolean>) => {
    setBusy(true);
    try {
      if (await action()) closed();
    } finally {
      setBusy(false);
    }
  };
  const isAccepted = accepted === "true";
  const resultReady = Boolean(date) && (isAccepted ? Boolean(scan) : Boolean(comment.trim()));

  return (
    <div className="space-y-2 text-sm">
      {row.status === "PendingOwner" && invited && (
        <p>{t("construction.qaQc.owner.invitedOn", { date: formatDate(invited, lang) })}</p>
      )}
      {canAct && (
        <Button
          size="sm"
          variant={quiet ? "outline" : "default"}
          onClick={() => open(row.status === "InternallyAccepted" ? "invite" : "result")}
          data-testid={`qa-qc-owner-${row.id}`}
        >
          {row.status === "InternallyAccepted" ? (
            <CalendarCheck className="mr-2 h-4 w-4" />
          ) : (
            <ClipboardCheck className="mr-2 h-4 w-4" />
          )}
          {t(
            row.status === "InternallyAccepted"
              ? "construction.qaQc.owner.inviteAction"
              : "construction.qaQc.owner.resultAction",
          )}
        </Button>
      )}
      <Dialog open={dialog === "invite"} onOpenChange={(next) => !busy && !next && closed()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("construction.qaQc.owner.inviteTitle")}</DialogTitle>
          </DialogHeader>
          <div className="space-y-1.5">
            <Label htmlFor="qa-invite-date">{t("construction.qaQc.owner.inviteDate")}</Label>
            <Input
              id="qa-invite-date"
              type="date"
              required
              min={minInvite}
              max={todayIsoDate()}
              value={date}
              onChange={(event) => setDate(event.target.value)}
            />
            <p className="text-xs text-muted-foreground">
              {t("construction.qaQc.owner.inviteHint")}
            </p>
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={closed}>
              {t("common.cancel")}
            </Button>
            <Button disabled={busy || !date} onClick={() => void run(() => onInvite(date))}>
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <Dialog open={dialog === "result"} onOpenChange={(next) => !busy && !next && closed()}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("construction.qaQc.owner.resultTitle")}</DialogTitle>
          </DialogHeader>
          <div className="space-y-4">
            <fieldset className="space-y-1.5">
              <legend className="text-sm font-medium">
                {t("construction.qaQc.owner.resultOutcome")}
              </legend>
              <div className="flex flex-wrap gap-4">
                {["true", "false"].map((value) => (
                  <label key={value} className="flex items-center gap-2">
                    <input
                      type="radio"
                      name={`qa-owner-outcome-${row.id}`}
                      value={value}
                      checked={accepted === value}
                      onChange={() => setAccepted(value)}
                    />
                    {t(
                      value === "true"
                        ? "construction.qaQc.owner.resultAccepted"
                        : "construction.qaQc.owner.resultRejected",
                    )}
                  </label>
                ))}
              </div>
            </fieldset>
            <div className="space-y-1.5">
              <Label htmlFor="qa-result-date">{t("construction.qaQc.owner.resultDate")}</Label>
              <Input
                id="qa-result-date"
                type="date"
                required
                min={invited}
                max={todayIsoDate()}
                value={date}
                onChange={(event) => setDate(event.target.value)}
              />
            </div>
            {isAccepted && (
              <div className="space-y-1.5">
                <Label htmlFor="qa-result-scan">{t("construction.qaQc.owner.signedScan")}</Label>
                <SearchableSelect
                  id="qa-result-scan"
                  required
                  ariaLabel={t("construction.qaQc.owner.signedScan")}
                  value={scan}
                  onChange={setScan}
                  placeholder={t("construction.qaQc.owner.signedScanPlaceholder")}
                  emptyText={t("common.noResults")}
                  options={documents.map((document) => ({
                    value: String(document.id),
                    label: document.originalFileName,
                  }))}
                />
                <p className="text-xs text-muted-foreground">
                  {t(
                    documents.length === 0
                      ? "construction.qaQc.owner.noDocuments"
                      : "construction.qaQc.owner.signedScanHint",
                  )}
                </p>
              </div>
            )}
            <div className="space-y-1.5">
              <Label htmlFor="qa-result-comment">
                {t(
                  isAccepted
                    ? "construction.qaQc.owner.commentOptional"
                    : "construction.qaQc.owner.commentRequired",
                )}
              </Label>
              <Textarea
                id="qa-result-comment"
                required={!isAccepted}
                maxLength={2000}
                value={comment}
                onChange={(event) => setComment(event.target.value)}
              />
            </div>
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={closed}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={busy || !resultReady}
              onClick={() =>
                void run(() =>
                  onResult({
                    accepted: isAccepted,
                    resultDate: date,
                    comment: comment.trim() || undefined,
                    signedDocumentId: isAccepted ? Number(scan) : null,
                  }),
                )
              }
            >
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}

/** Why a dossier came back, and every step it has been through. */
export function QaQcReviewHistory({
  row,
  documents,
}: {
  row: QaQcDossierResponse;
  documents: ProjectDocumentResponse[];
}) {
  const { t, lang } = useI18n();
  if (row.reviews.length === 0) return null;
  const last = row.reviews[row.reviews.length - 1];
  const returned =
    (row.status === "Draft" || row.status === "PendingSiteCheck") &&
    RETURN_ACTIONS.includes(last.action);
  return (
    <div className="space-y-2 text-sm">
      {returned && last.comment && (
        <p role="status" className="rounded-lg chip-warning p-3">
          {t("construction.qaQc.returnNotice", { reason: last.comment })}
        </p>
      )}
      <details data-testid={`qa-qc-history-${row.id}`}>
        <summary className="cursor-pointer text-muted-foreground">
          {t("construction.qaQc.history.title", { count: row.reviews.length })}
        </summary>
        <ol className="mt-2 space-y-2 border-l pl-3">
          {row.reviews.map((item) => (
            <li key={item.id} className="break-words">
              <p className="font-medium">{t(`construction.qaQc.history.action.${item.action}`)}</p>
              <p className="text-xs text-muted-foreground">
                {item.actorName} · {formatDate(item.at, lang)}
                {item.eventDate ? ` · ${formatDate(item.eventDate, lang)}` : ""}
              </p>
              {item.comment && <p>{item.comment}</p>}
              {item.signedDocumentId != null && (
                <p className="text-xs">
                  {(() => {
                    const scan = documents.find(
                      (document) => document.id === item.signedDocumentId,
                    );
                    return scan
                      ? t("construction.qaQc.history.signedScan", { name: scan.originalFileName })
                      : t("construction.qaQc.history.signedScanUnnamed");
                  })()}
                </p>
              )}
            </li>
          ))}
        </ol>
      </details>
    </div>
  );
}
