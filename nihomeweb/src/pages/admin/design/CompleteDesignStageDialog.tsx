import { useCallback, useEffect, useId, useRef, useState } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { LocalizedFileInput } from "@/components/ui/localized-inputs";
import { Textarea } from "@/components/ui/textarea";
import { useUiError } from "@/hooks/useUiError";
import { extractApiField } from "@/lib/apiError";
import { newIdempotencyKey } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type CompleteDesignStageRequest,
  type DesignDecisionDetails,
  type DesignProjectResponse,
  type DesignReviewStage,
  type DesignStagePreview,
  type ProjectDocumentResponse,
} from "@/services/adminApi";

const keyPrefix = "designProjects.reviews.complete";

export function DesignDecisionFields({
  value,
  onChange,
  invalidField,
}: {
  value: DesignDecisionDetails;
  onChange: (value: DesignDecisionDetails) => void;
  invalidField?: string | null;
}) {
  const { t } = useI18n();
  const id = useId();
  return (
    <div className="grid gap-3 sm:grid-cols-2">
      {(
        [
          ["clientDecisionSpeaker", "speaker", 200],
          ["clientDecisionChannel", "channel", 80],
          ["clientDecisionStatedOn", "date", undefined],
          ["clientDecisionEvidenceSource", "source", 1000],
        ] as const
      ).map(([field, label, maxLength]) => (
        <div className="space-y-1" key={field}>
          <Label htmlFor={id + field}>{t(keyPrefix + "." + label)}</Label>
          <Input
            id={id + field}
            aria-invalid={invalidField === field}
            type={label === "date" ? "date" : "text"}
            value={value[field] ?? ""}
            maxLength={maxLength}
            onChange={(event) => onChange({ ...value, [field]: event.target.value })}
          />
        </div>
      ))}
    </div>
  );
}

const sources = {
  Concept: { category: "DesignConcept", entityType: "ConceptOption" },
  BasicDesign: { category: "DesignBasic", entityType: "BasicDesignDoc" },
  ShopDrawing: { category: "DesignShopDrawing", entityType: "ShopDrawing" },
} as const;

export function CompleteDesignStageDialog({
  project,
  stage,
  onChanged,
  onOpenReviews,
}: {
  project: DesignProjectResponse;
  stage: DesignReviewStage;
  onChanged: () => void | Promise<unknown>;
  onOpenReviews: () => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [open, setOpen] = useState(false);
  const [optionId, setOptionId] = useState<number>();
  const [preview, setPreview] = useState<DesignStagePreview | null>(null);
  const [documents, setDocuments] = useState<ProjectDocumentResponse[]>([]);
  const [decision, setDecision] =
    useState<CompleteDesignStageRequest["decision"]>("ClientApproved");
  const [details, setDetails] = useState<DesignDecisionDetails>({});
  const [reason, setReason] = useState("");
  const [acceptanceId, setAcceptanceId] = useState<number>();
  const [signedBy, setSignedBy] = useState("");
  const [signedOn, setSignedOn] = useState("");
  const [upload, setUpload] = useState<File | null>(null);
  const [busy, setBusy] = useState(false);
  const [invalidField, setInvalidField] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [documentsError, setDocumentsError] = useState<string | null>(null);
  const request = useRef<{ data: string; key: string }>();
  const uploadRequest = useRef<{ file: File; target: string; key: string }>();
  const loadId = useRef(0);
  const id = useId();
  const root = project.operationalProjectId;

  const load = useCallback(async () => {
    const sequence = ++loadId.current;
    setError(null);
    setDocuments([]);
    setDocumentsError(null);
    const pendingDocuments = root
      ? adminApi.listProjectDocuments(root, project.id).then(
          (files) => {
            if (sequence === loadId.current) setDocuments(files.data);
          },
          (failure: unknown) => {
            if (sequence === loadId.current) setDocumentsError(uiError(failure));
          },
        )
      : undefined;
    try {
      const result = await adminApi.previewDesignStage(project.id, stage, optionId);
      if (sequence !== loadId.current) return;
      setPreview(result.data);
      if (result.data.reusableReview) setDecision("AdvanceOnly");
      else setDecision((current) => (current === "AdvanceOnly" ? "ClientApproved" : current));
    } catch (failure) {
      if (sequence === loadId.current) setError(uiError(failure));
    }
    await pendingDocuments;
  }, [project.id, stage, optionId, root, uiError]);

  useEffect(() => {
    if (open) void load();
    return () => {
      loadId.current++;
    };
  }, [open, load]);

  if (project.currentStage !== stage || project.status === "Cancelled") return null;

  const source = sources[stage];
  const sourcesInSet = new Set(
    documents
      .filter((doc) => preview?.files.some((file) => file.id === doc.id))
      .map((doc) => doc.sourceRecordId),
  );
  if (preview?.selectedConceptOptionId) sourcesInSet.add(preview.selectedConceptOptionId);
  const acceptance = documents.filter(
    (doc) =>
      doc.sourceEntityType === source.entityType &&
      sourcesInSet.has(doc.sourceRecordId) &&
      !preview?.files.some((file) => file.id === doc.id) &&
      ["application/pdf", "image/jpeg", "image/png"].includes(doc.contentType ?? ""),
  );
  const selectedAcceptance = acceptance.find((doc) => doc.id === acceptanceId);
  const noOption = stage === "Concept" && preview?.conceptOptions.length === 0;
  const approving = decision === "ClientApproved";
  const canSubmit =
    preview?.canEdit &&
    !preview.openReview &&
    ((!approving && decision !== "AdvanceOnly") || preview.canFinalize) &&
    (stage !== "Concept" || Boolean(preview.conceptRevisionId));

  const submit = async () => {
    if (!preview || !canSubmit || busy) return;
    setBusy(true);
    setError(null);
    setInvalidField(null);
    const payload: CompleteDesignStageRequest = {
      stage,
      conceptRevisionId: preview.conceptRevisionId,
      latestNonDraftReviewId: preview.latestNonDraftReviewId,
      files: preview.files.map(({ id: fileId, sha256 }) => ({ id: fileId, sha256 })),
      decision,
    };
    if (approving) {
      payload.clientAcceptanceDocumentId = acceptanceId;
      payload.clientAcceptanceSignedBy = signedBy;
      if (signedOn) payload.clientAcceptanceSignedOn = signedOn;
    } else if (decision !== "AdvanceOnly") {
      Object.assign(payload, details, { reason });
    }
    const data = JSON.stringify(payload);
    if (request.current?.data !== data) request.current = { data, key: newIdempotencyKey() };
    try {
      await adminApi.completeDesignStage(project.id, payload, request.current.key);
      request.current = undefined;
      setOpen(false);
      await onChanged();
    } catch (failure) {
      setInvalidField(extractApiField(failure));
      setError(uiError(failure));
    } finally {
      setBusy(false);
    }
  };
  const sendFile = async () => {
    const recordId = [...sourcesInSet].find((value): value is number => value != null);
    if (!root || !recordId || !upload || busy) return;
    const target = `${root}/${source.entityType}/${recordId}`;
    if (uploadRequest.current?.file !== upload || uploadRequest.current.target !== target) {
      uploadRequest.current = { file: upload, target, key: newIdempotencyKey() };
    }
    setBusy(true);
    setError(null);
    try {
      const { data } = await adminApi.uploadProjectDocument(
        root,
        upload,
        source.category,
        uploadRequest.current.key,
        {
          module: "Design",
          entityType: source.entityType,
          recordId,
        },
      );
      uploadRequest.current = undefined;
      setAcceptanceId(data.id);
      setUpload(null);
      await load();
    } catch (failure) {
      setError(uiError(failure));
    } finally {
      setBusy(false);
    }
  };

  const retrySync = async (documentId: number) => {
    if (!root || busy) return;
    setBusy(true);
    setError(null);
    try {
      await adminApi.retryProjectDocument(root, documentId);
      await load();
    } catch (failure) {
      setError(uiError(failure));
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <Dialog
        open={open}
        onOpenChange={(next) => {
          if (busy) return;
          if (next) setPreview(null);
          setOpen(next);
        }}
      >
        <DialogTrigger asChild>
          <Button size="sm" variant="outline">
            {t(keyPrefix + ".title")}
          </Button>
        </DialogTrigger>
        <DialogContent className="max-h-[90dvh] overflow-y-auto sm:max-w-2xl">
          <DialogHeader>
            <DialogTitle>{t(keyPrefix + ".title")}</DialogTitle>
            <DialogDescription>{t(keyPrefix + ".hint")}</DialogDescription>
          </DialogHeader>
          {!preview && !error && <p>{t("common.loading")}</p>}
          {noOption && (
            <p className="text-sm text-muted-foreground" role="status">
              {t(keyPrefix + ".noOption")}
            </p>
          )}
          {preview && !noOption && (
            <div className="grid gap-3 text-sm">
              {stage === "Concept" && (
                <div className="space-y-1">
                  <Label htmlFor={id + "option"}>{t(keyPrefix + ".option")}</Label>
                  <select
                    className="w-full rounded-md border bg-background p-2"
                    id={id + "option"}
                    value={preview.selectedConceptOptionId ?? ""}
                    onChange={(event) => {
                      setPreview(null);
                      setAcceptanceId(undefined);
                      setUpload(null);
                      setOptionId(event.target.value ? Number(event.target.value) : undefined);
                    }}
                  >
                    <option value="" disabled={preview.conceptOptions.length === 1}>
                      {t(keyPrefix + ".choose")}
                    </option>
                    {preview.conceptOptions.map((item) => (
                      <option key={item.id} value={item.id}>
                        {item.name} · R{String(item.latestRevisionNumber ?? "–").padStart(2, "0")}
                      </option>
                    ))}
                  </select>
                </div>
              )}
              {preview.openReview && (
                <Button
                  variant="outline"
                  onClick={() => {
                    setOpen(false);
                    onOpenReviews();
                  }}
                >
                  {t(keyPrefix + ".openReview", { id: preview.openReview.id })}
                </Button>
              )}
              {!preview.canFinalize && (
                <p>
                  {preview.designLeadNames.length
                    ? t(keyPrefix + ".leadOnly", { names: preview.designLeadNames.join(", ") })
                    : t(keyPrefix + ".noLead")}
                </p>
              )}
              {preview.files.length > 0 && (
                <div>
                  <h3 className="text-sm font-medium leading-none">{t(keyPrefix + ".files")}</h3>
                  <ul className="list-inside list-disc">
                    {preview.files.map((file) => (
                      <li className="break-all" key={file.id}>
                        {file.name}
                      </li>
                    ))}
                  </ul>
                </div>
              )}
              {preview.missingItems.length > 0 && (
                <div>
                  <h3 className="text-sm font-medium leading-none">{t(keyPrefix + ".missing")}</h3>
                  <ul className="list-inside list-disc">
                    {preview.missingItems.map((item, index) => (
                      <li key={index}>
                        {(item.kind === "approval" || item.kind === "primaryFile") &&
                        stage !== "Concept" &&
                        item.recordId != null ? (
                          <button
                            type="button"
                            className="text-primary underline"
                            onClick={() => {
                              setOpen(false);
                              requestAnimationFrame(() => {
                                document
                                  .getElementById(
                                    `${stage === "BasicDesign" ? "basic-design-doc" : "shop-drawing"}-${item.recordId}`,
                                  )
                                  ?.scrollIntoView();
                              });
                            }}
                          >
                            {item.label}
                          </button>
                        ) : item.kind === "checklist" || item.kind === "discipline" ? (
                          t(keyPrefix + ".item." + item.code)
                        ) : (
                          item.label
                        )}
                        {(item.kind === "primaryFile" ||
                          item.kind === "approval" ||
                          item.kind === "feedback") &&
                          " · " +
                            [
                              documents.find((entry) => entry.id === item.documentId)
                                ?.originalFileName,
                              t(keyPrefix + ".item." + item.code),
                            ]
                              .filter(Boolean)
                              .join(" · ")}
                        {root &&
                          preview.canEdit &&
                          item.documentId != null &&
                          documents.some(
                            (entry) =>
                              entry.id === item.documentId && entry.syncStatus === "Failed",
                          ) && (
                            <Button
                              size="sm"
                              variant="outline"
                              className="ml-2"
                              disabled={busy}
                              onClick={() =>
                                item.documentId != null && void retrySync(item.documentId)
                              }
                            >
                              {t("common.retry")}
                            </Button>
                          )}
                      </li>
                    ))}
                  </ul>
                </div>
              )}
              {preview.skippedDrawings.length > 0 && (
                <p>
                  {t(keyPrefix + ".skipped", {
                    names: preview.skippedDrawings.map((item) => item.drawingCode).join(", "),
                  })}
                </p>
              )}
              {preview.reusableReview ? (
                <div>
                  <p>{t(keyPrefix + ".reuse")}</p>
                  <p>{t(keyPrefix + ".reuseOptions")}</p>
                </div>
              ) : (
                <div className="space-y-1">
                  <Label htmlFor={id + "decision"}>{t(keyPrefix + ".decision")}</Label>
                  <select
                    id={id + "decision"}
                    className="w-full rounded-md border bg-background p-2"
                    value={decision}
                    onChange={(event) =>
                      setDecision(event.target.value as CompleteDesignStageRequest["decision"])
                    }
                  >
                    <option value="ClientApproved" disabled={!preview.canFinalize}>
                      {t("designProjects.reviews.status.ClientApproved")}
                    </option>
                    <option value="ClientChangesRequested">
                      {t("designProjects.reviews.status.ClientChangesRequested")}
                    </option>
                    <option value="Rejected">{t("designProjects.reviews.status.Rejected")}</option>
                  </select>
                </div>
              )}
              {(approving || decision === "AdvanceOnly") &&
                preview.canFinalize &&
                preview.discardedOptions.length > 0 && (
                  <p>
                    {t(keyPrefix + ".discard", {
                      names: preview.discardedOptions.map((item) => item.name).join(", "),
                    })}
                  </p>
                )}
              {approving && preview.canFinalize && (
                <>
                  <Label htmlFor={id + "acceptance"}>{t(keyPrefix + ".acceptance")}</Label>
                  <select
                    id={id + "acceptance"}
                    aria-invalid={invalidField === "clientAcceptanceDocumentId"}
                    className="w-full rounded-md border bg-background p-2"
                    value={acceptanceId ?? ""}
                    onChange={(event) =>
                      setAcceptanceId(event.target.value ? Number(event.target.value) : undefined)
                    }
                  >
                    <option value="">{t(keyPrefix + ".choose")}</option>
                    {acceptance.map((doc) => (
                      <option key={doc.id} value={doc.id}>
                        {doc.originalFileName} ·{" "}
                        {t(`operationalProjects.documents.syncStatus.${doc.syncStatus}`)}
                      </option>
                    ))}
                  </select>
                  {root && selectedAcceptance?.syncStatus === "Failed" && (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => void retrySync(selectedAcceptance.id)}
                    >
                      {t("common.retry")}
                    </Button>
                  )}
                  <div className="flex flex-wrap gap-2">
                    <LocalizedFileInput
                      accept="application/pdf,image/jpeg,image/png"
                      onChange={(event) => setUpload(event.target.files?.[0] ?? null)}
                    />
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy || !upload || !sourcesInSet.size}
                      onClick={() => void sendFile()}
                    >
                      {t("concepts.dossier.uploadAcceptance")}
                    </Button>
                  </div>
                  <Label htmlFor={id + "signer"}>{t(keyPrefix + ".signer")}</Label>
                  <Input
                    id={id + "signer"}
                    aria-invalid={invalidField === "clientAcceptanceSignedBy"}
                    maxLength={200}
                    value={signedBy}
                    onChange={(event) => setSignedBy(event.target.value)}
                  />
                  <Label htmlFor={id + "signed"}>{t(keyPrefix + ".signed")}</Label>
                  <Input
                    id={id + "signed"}
                    aria-invalid={
                      invalidField === "clientAcceptanceSignedOn" ||
                      invalidField === "clientAcceptanceSignedAt"
                    }
                    type="date"
                    value={signedOn}
                    onChange={(event) => setSignedOn(event.target.value)}
                  />
                </>
              )}
              {!approving && decision !== "AdvanceOnly" && (
                <>
                  <Label htmlFor={id + "reason"}>{t(keyPrefix + ".reason")}</Label>
                  <Textarea
                    id={id + "reason"}
                    aria-invalid={invalidField === "reason"}
                    maxLength={4000}
                    value={reason}
                    onChange={(event) => setReason(event.target.value)}
                  />
                  <DesignDecisionFields
                    value={details}
                    onChange={setDetails}
                    invalidField={invalidField}
                  />
                </>
              )}
            </div>
          )}
          {preview && !noOption && approving && selectedAcceptance?.syncStatus !== "Synced" && (
            <p className="text-sm text-muted-foreground">{t(keyPrefix + ".needAcceptance")}</p>
          )}
          {error && (
            <p className="text-sm text-destructive" role="alert">
              {error}
            </p>
          )}
          {preview && approving && documentsError && (
            <p className="text-sm text-destructive" role="alert">
              {documentsError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={() => void load()}>
              {t("common.refresh")}
            </Button>
            {!noOption && (
              <Button
                disabled={
                  busy || !canSubmit || (approving && selectedAcceptance?.syncStatus !== "Synced")
                }
                onClick={() => void submit()}
              >
                {t(keyPrefix + (decision === "AdvanceOnly" ? ".advance" : ".save"))}
              </Button>
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
