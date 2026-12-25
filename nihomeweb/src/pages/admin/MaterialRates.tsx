import { FieldScope } from "@/components/ui/field-scope";
import { useUiError } from "@/hooks/useUiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  ArrowLeft,
  ArrowRight,
  CheckCircle2,
  Download,
  FileCheck2,
  FileSpreadsheet,
  Info,
  Loader2,
  Pencil,
  Plus,
  RefreshCw,
  Search,
  ShieldCheck,
  Trash2,
  UploadCloud,
  XCircle,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { readQuoteReturnTo } from "@/lib/quoteCatalogSetup";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { MaterialRatesNav } from "@/components/admin/MaterialRatesNav";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { getActiveCurrency, groupNumber } from "@/lib/numberFormat";
import { formatMoney, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type CsvImportError,
  type MaterialRateCatalogResponse,
  type MaterialRateLineResponse,
  type MaterialRateRevisionResponse,
  type MaterialRateRevisionStatus,
  type UpsertInvestmentRateLineRequest,
  type UpsertMaterialRateCatalogRequest,
} from "@/services/adminApi";
import { InfoTip } from "@/components/ui/info-tip";
import { MATERIAL_RATE_STATUS_STYLES as STATUS_STYLES } from "@/lib/crmStatusStyles";

const catalogType = "InvestmentRate";

const emptyCatalog = (): UpsertMaterialRateCatalogRequest => ({
  catalogType,
  code: "",
  name: "",
  description: "",
  currency: getActiveCurrency(),
  isActive: true,
});

const today = () => todayIsoDate();
const formatFileSize = (bytes: number) =>
  bytes < 1024 * 1024
    ? `${groupNumber(Math.max(1, Math.round(bytes / 1024)))} KB`
    : `${groupNumber((bytes / (1024 * 1024)).toFixed(1))} MB`;
const exceedsIntegerDigits = (value: string, maximumDigits: number) =>
  (value.split(".")[0].replace(/^0+/, "").length || 1) > maximumDigits;
const toScaledInteger = (value: string, scale: number) => {
  const [integer, fraction = ""] = value.split(".");
  return BigInt(integer) * 10n ** BigInt(scale) + BigInt((fraction || "0").padEnd(scale, "0"));
};
const exceedsInvestmentAmountMaximum = (norm: string, rate: string, waste: string) =>
  toScaledInteger(norm, 6) * toScaledInteger(rate, 4) * (1_000_000n + toScaledInteger(waste, 4)) >
  999_999_999_999_999_999n * 1_000_000_000_000n;

const IMPORT_FIELD_KEYS: Record<string, string> = {
  MaterialCode: "materialRates.field.materialCode",
  ItemCode: "materialRates.field.itemCode",
  MaterialName: "materialRates.field.materialName",
  ItemName: "materialRates.field.itemName",
  Unit: "materialRates.field.unit",
  Quantity: "materialRates.field.quantity",
  NormPerSqm: "materialRates.field.normPerSqm",
  UnitRate: "materialRates.field.unitRate",
  UnitPrice: "materialRates.field.unitRate",
  WastePercent: "materialRates.field.wastePercent",
  AmountPerSqm: "materialRates.field.amountPerSqm",
  TotalAmount: "materialRates.field.totalAmount",
};

interface LineForm {
  itemCode: string;
  itemName: string;
  unit: string;
  unitPrice: string;
  normPerSqm: string;
  wastePercent: string;
}

const emptyLine: LineForm = {
  itemCode: "",
  itemName: "",
  unit: "",
  unitPrice: "",
  normPerSqm: "",
  wastePercent: "",
};

const AdminMaterialRates = () => {
  const uiError = useUiError();
  const { lang, t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.materialRatesManage);
  const canApprove = has(ADMIN_PERMS.materialRatesApprove);
  const canViewQuotes = has(ADMIN_PERMS.quotes);

  const [catalogs, setCatalogs] = useState<MaterialRateCatalogResponse[]>([]);
  const [selectedCatalogId, setSelectedCatalogId] = useState<number | null>(null);
  const [revisions, setRevisions] = useState<MaterialRateRevisionResponse[]>([]);
  const [selectedRevision, setSelectedRevision] = useState<MaterialRateRevisionResponse | null>(
    null,
  );
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [includeInactive, setIncludeInactive] = useState(false);
  const [loading, setLoading] = useState(true);
  const [revisionLoading, setRevisionLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [bulkDeleteFailures, setBulkDeleteFailures] = useState<
    Array<{ id: number; name: string; message: string }>
  >([]);
  const [lineOpen, setLineOpen] = useState(false);
  const [editingLine, setEditingLine] = useState<MaterialRateLineResponse | null>(null);
  const [lineForm, setLineForm] = useState<LineForm>(emptyLine);
  const [lineSaving, setLineSaving] = useState(false);
  const [lineError, setLineError] = useState<string | null>(null);
  const [deletingLine, setDeletingLine] = useState<MaterialRateLineResponse | null>(null);
  const [lineDeleting, setLineDeleting] = useState(false);

  const apiErrorMessage = useCallback(
    (err: unknown) => {
      const responseData = (err as { response?: { data?: { messageKey?: string } } }).response
        ?.data;
      return responseData?.messageKey ? t(responseData.messageKey) : uiError(err);
    },
    [t, uiError],
  );

  const selectedCatalog = useMemo(
    () => catalogs.find((catalog) => catalog.id === selectedCatalogId) ?? null,
    [catalogs, selectedCatalogId],
  );
  const visibleCatalogIds = useMemo(() => catalogs.map((catalog) => catalog.id), [catalogs]);

  const activeCatalog = useRef(selectedCatalogId);
  const activeRevision = useRef(selectedRevision?.id);
  const revisionLoad = useRef(0);
  activeCatalog.current = selectedCatalogId;
  activeRevision.current = selectedRevision?.id;

  const startListRequest = useRequestGuard();
  const loadCatalogs = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listMaterialRateCatalogs(
        settledSearch,
        includeInactive,
        catalogType,
      );
      if (!isCurrent()) return;
      setCatalogs(data);
      setSelectedCatalogId((current) => {
        if (current && data.some((catalog) => catalog.id === current)) return current;
        return data[0]?.id ?? null;
      });
    } catch (err) {
      if (!isCurrent()) return;
      setError(uiError(err));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [includeInactive, settledSearch, startListRequest, uiError]);

  const loadRevisions = useCallback(
    async (catalogId: number) => {
      const request = ++revisionLoad.current;
      setRevisionLoading(true);
      try {
        const { data } = await adminApi.listMaterialRateRevisions(catalogId);
        if (request !== revisionLoad.current || activeCatalog.current !== catalogId) return;
        setRevisions(data);
        setSelectedRevision((current) =>
          current && data.some((revision) => revision.id === current.id)
            ? (data.find((revision) => revision.id === current.id) ?? null)
            : (data[0] ?? null),
        );
      } catch (err) {
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        });
      } finally {
        if (request === revisionLoad.current) setRevisionLoading(false);
      }
    },
    [t, toast, uiError],
  );

  const deleteCatalogRequest = useCallback(
    (id: number) => adminApi.deleteMaterialRateCatalog(id),
    [],
  );
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection({
    visibleIds: visibleCatalogIds,
    deleteOne: deleteCatalogRequest,
    confirmMessage: t("materialRates.catalog.deleteManyConfirm"),
    onAfter: async ({ failures }) => {
      setBulkDeleteFailures(
        failures.map(({ id, reason }) => ({
          id,
          name: catalogs.find((catalog) => catalog.id === id)?.name ?? String(id),
          message: apiErrorMessage(reason),
        })),
      );
      await loadCatalogs();
    },
  });

  useEffect(() => {
    const timer = window.setTimeout(() => void loadCatalogs(), 300);
    return () => window.clearTimeout(timer);
  }, [loadCatalogs]);

  useEffect(() => {
    if (selectedCatalogId) void loadRevisions(selectedCatalogId);
    else {
      setRevisions([]);
      setSelectedRevision(null);
    }
  }, [loadRevisions, selectedCatalogId]);

  useEffect(() => {
    clearSelection();
    setBulkDeleteFailures([]);
  }, [clearSelection, includeInactive, settledSearch]);

  const [catalogOpen, setCatalogOpen] = useState(false);
  const [catalogForm, setCatalogForm] = useState<UpsertMaterialRateCatalogRequest>(emptyCatalog());
  const [editingCatalogId, setEditingCatalogId] = useState<number | null>(null);
  const [catalogSaving, setCatalogSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const openCatalogForm = useCallback(() => {
    setEditingCatalogId(null);
    setCatalogForm(emptyCatalog());
    setFormError(null);
    setCatalogOpen(true);
  }, []);

  // Arriving from a quote form (QuoteCatalogEmptyState): open the create dialog
  // once and keep a way back to the quote the user was preparing.
  const [searchParams, setSearchParams] = useSearchParams();
  const quoteReturnTo = readQuoteReturnTo(searchParams.get("returnTo"));
  useEffect(() => {
    if (searchParams.get("create") !== "1") return;
    if (canManage) openCatalogForm();
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.delete("create");
        return next;
      },
      { replace: true },
    );
  }, [canManage, openCatalogForm, searchParams, setSearchParams]);

  const openCatalogEdit = () => {
    if (!selectedCatalog) return;
    setEditingCatalogId(selectedCatalog.id);
    setCatalogForm({
      catalogType,
      code: selectedCatalog.code,
      name: selectedCatalog.name,
      description: selectedCatalog.description,
      currency: selectedCatalog.currency,
      isActive: selectedCatalog.isActive,
    });
    setFormError(null);
    setCatalogOpen(true);
  };

  const saveCatalog = async () => {
    const code = catalogForm.code.trim().toUpperCase();
    const name = catalogForm.name.trim();
    const currency = getActiveCurrency();
    if (!/^[A-Z0-9][A-Z0-9._-]{0,49}$/.test(code)) {
      setFormError(t("materialRates.validation.catalogCode"));
      return;
    }
    if (!name || name.length > 200 || !/^[A-Z]{3}$/.test(currency)) {
      setFormError(t("materialRates.validation.catalogFields"));
      return;
    }
    if ((catalogForm.description?.trim().length ?? 0) > 1000) {
      setFormError(t("materialRates.validation.description"));
      return;
    }
    setCatalogSaving(true);
    setFormError(null);
    try {
      const request = {
        ...catalogForm,
        code,
        name,
        currency,
        description: catalogForm.description?.trim() || null,
      };
      if (editingCatalogId) await adminApi.updateMaterialRateCatalog(editingCatalogId, request);
      else await adminApi.createMaterialRateCatalog(request);
      setCatalogOpen(false);
      toast({
        title: t(
          editingCatalogId ? "materialRates.catalog.updated" : "materialRates.catalog.created",
        ),
      });
      await loadCatalogs();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setCatalogSaving(false);
    }
  };

  const [revisionOpen, setRevisionOpen] = useState(false);
  const [effectiveFrom, setEffectiveFrom] = useState(today());
  const [effectiveTo, setEffectiveTo] = useState("");
  const [revisionNote, setRevisionNote] = useState("");
  const [revisionSaving, setRevisionSaving] = useState(false);

  const createRevision = async () => {
    if (!selectedCatalogId || !effectiveFrom) {
      setFormError(t("materialRates.validation.effectiveFrom"));
      return;
    }
    if (effectiveTo && effectiveTo < effectiveFrom) {
      setFormError(t("materialRates.validation.dateRange"));
      return;
    }
    if (revisionNote.trim().length > 1000) {
      setFormError(t("materialRates.validation.note"));
      return;
    }
    setRevisionSaving(true);
    setFormError(null);
    try {
      const { data } = await adminApi.createMaterialRateRevision(selectedCatalogId, {
        effectiveFrom,
        effectiveTo: effectiveTo || null,
        note: revisionNote.trim() || null,
      });
      setRevisionOpen(false);
      setSelectedRevision(data);
      toast({ title: t("materialRates.revision.created") });
      await loadRevisions(selectedCatalogId);
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setRevisionSaving(false);
    }
  };

  const [importErrors, setImportErrors] = useState<CsvImportError[]>([]);
  const [importing, setImporting] = useState(false);
  const [pendingImportFile, setPendingImportFile] = useState<File | null>(null);
  const [importedCount, setImportedCount] = useState<number | null>(null);
  const [importConfirmOpen, setImportConfirmOpen] = useState(false);
  const selectImportFile = (file: File | null) => {
    if (!file || !selectedCatalogId || !selectedRevision) return;
    setImportErrors([]);
    setImportedCount(null);
    const extension = file.name.toLowerCase().split(".").pop();
    if (!extension || !["xlsx", "csv"].includes(extension) || file.size > 5 * 1024 * 1024) {
      setImportErrors([{ message: t("materialRates.validation.csv") }]);
      return;
    }
    if (file.size === 0) {
      setImportErrors([{ message: t("materialRates.validation.csvEmpty") }]);
      return;
    }
    setPendingImportFile(file);
  };

  const importCsv = async () => {
    if (!pendingImportFile || !selectedCatalogId || !selectedRevision) return;
    setImportConfirmOpen(false);
    setImporting(true);
    try {
      const { data } = await adminApi.importMaterialRateRevision(
        selectedCatalogId,
        selectedRevision.id,
        pendingImportFile,
      );
      setImportedCount(data.importedCount);
      setPendingImportFile(null);
      toast({ title: t("materialRates.import.done", { count: data.importedCount }) });
      await loadRevisions(selectedCatalogId);
    } catch (err) {
      const responseData = (err as { response?: { data?: { errors?: CsvImportError[] } } }).response
        ?.data;
      if (responseData?.errors?.length) setImportErrors(responseData.errors);
      else setImportErrors([{ message: uiError(err) }]);
    } finally {
      setImporting(false);
    }
  };

  const downloadTemplatePackage = async () => {
    try {
      const { data } = await adminApi.downloadMaterialRateExcelTemplate(lang, catalogType);
      const url = URL.createObjectURL(data);
      const link = document.createElement("a");
      link.href = url;
      link.download = t("materialRates.excel.fileName");
      link.click();
      URL.revokeObjectURL(url);
      toast({ title: t("materialRates.package.downloaded") });
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    }
  };

  const [deleteCatalogOpen, setDeleteCatalogOpen] = useState(false);
  const [deleteCatalogBusy, setDeleteCatalogBusy] = useState(false);
  const [deleteCatalogError, setDeleteCatalogError] = useState<string | null>(null);
  const deleteSelectedCatalog = async () => {
    if (!selectedCatalog) return;
    setDeleteCatalogBusy(true);
    setDeleteCatalogError(null);
    try {
      await deleteCatalogRequest(selectedCatalog.id);
      setDeleteCatalogOpen(false);
      setSelectedCatalogId(null);
      setRevisions([]);
      setSelectedRevision(null);
      toast({ title: t("materialRates.catalog.deleted") });
      await loadCatalogs();
    } catch (err) {
      setDeleteCatalogError(apiErrorMessage(err));
    } finally {
      setDeleteCatalogBusy(false);
    }
  };

  const [decision, setDecision] = useState<"approve" | "reject" | null>(null);
  const [decisionNote, setDecisionNote] = useState("");
  const [decisionBusy, setDecisionBusy] = useState(false);
  const runDecision = async () => {
    if (!decision || !selectedCatalogId || !selectedRevision) return;
    if (decision === "reject" && !decisionNote.trim()) {
      setFormError(t("materialRates.validation.rejectReason"));
      return;
    }
    if (decisionNote.trim().length > 1000) {
      setFormError(t("materialRates.validation.note"));
      return;
    }
    setDecisionBusy(true);
    setFormError(null);
    try {
      if (decision === "approve") {
        await adminApi.approveMaterialRateRevision(
          selectedCatalogId,
          selectedRevision.id,
          decisionNote,
        );
      } else {
        await adminApi.rejectMaterialRateRevision(
          selectedCatalogId,
          selectedRevision.id,
          decisionNote,
        );
      }
      toast({ title: t(`materialRates.action.${decision}Done`) });
      setDecision(null);
      setDecisionNote("");
      await loadRevisions(selectedCatalogId);
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setDecisionBusy(false);
    }
  };

  const applyRevision = (revision: MaterialRateRevisionResponse) => {
    if (revision.catalogId !== activeCatalog.current || revision.id !== activeRevision.current)
      return;
    setSelectedRevision(revision);
    setRevisions((current) => current.map((item) => (item.id === revision.id ? revision : item)));
  };

  const openNewLine = () => {
    setEditingLine(null);
    setLineForm(emptyLine);
    setLineError(null);
    setLineOpen(true);
  };

  const openEditLine = (line: MaterialRateLineResponse) => {
    setEditingLine(line);
    setLineForm({
      itemCode: line.materialCode,
      itemName: line.materialName,
      unit: line.unit,
      unitPrice: line.unitRate,
      normPerSqm: line.normPerSqm,
      wastePercent: line.wastePercent,
    });
    setLineError(null);
    setLineOpen(true);
  };

  const validateInvestmentLine = (): UpsertInvestmentRateLineRequest | null => {
    const materialCode = lineForm.itemCode.trim();
    const materialName = lineForm.itemName.trim();
    const unit = lineForm.unit.trim();
    if (!materialCode || materialCode.length > 50) {
      setLineError(t("materialRates.investmentLine.validation.code"));
      return null;
    }
    if (!materialName || materialName.length > 200) {
      setLineError(t("materialRates.investmentLine.validation.name"));
      return null;
    }
    if (!unit || unit.length > 30) {
      setLineError(t("materialRates.line.validation.unit"));
      return null;
    }
    if (!lineForm.normPerSqm) {
      setLineError(t("materialRates.investmentLine.validation.normRequired"));
      return null;
    }
    if (Number(lineForm.normPerSqm) <= 0) {
      setLineError(t("materialRates.investmentLine.validation.normPositive"));
      return null;
    }
    if (!/^\d+(?:\.\d{1,6})?$/.test(lineForm.normPerSqm)) {
      setLineError(t("materialRates.investmentLine.validation.normScale"));
      return null;
    }
    if (!lineForm.unitPrice) {
      setLineError(t("materialRates.investmentLine.validation.rateRequired"));
      return null;
    }
    if (Number(lineForm.unitPrice) < 0) {
      setLineError(t("materialRates.investmentLine.validation.rateNonNegative"));
      return null;
    }
    if (!/^\d+(?:\.\d{1,4})?$/.test(lineForm.unitPrice)) {
      setLineError(t("materialRates.investmentLine.validation.rateScale"));
      return null;
    }
    if (!lineForm.wastePercent) {
      setLineError(t("materialRates.investmentLine.validation.wasteRequired"));
      return null;
    }
    if (Number(lineForm.wastePercent) < 0 || Number(lineForm.wastePercent) > 100) {
      setLineError(t("materialRates.investmentLine.validation.wasteRange"));
      return null;
    }
    if (!/^\d+(?:\.\d{1,4})?$/.test(lineForm.wastePercent)) {
      setLineError(t("materialRates.investmentLine.validation.wasteScale"));
      return null;
    }
    if (exceedsIntegerDigits(lineForm.normPerSqm, 12)) {
      setLineError(t("materialRates.investmentLine.validation.normMaximum"));
      return null;
    }
    if (exceedsIntegerDigits(lineForm.unitPrice, 14)) {
      setLineError(t("materialRates.investmentLine.validation.rateMaximum"));
      return null;
    }
    if (
      exceedsInvestmentAmountMaximum(lineForm.normPerSqm, lineForm.unitPrice, lineForm.wastePercent)
    ) {
      setLineError(t("materialRates.investmentLine.validation.amountMaximum"));
      return null;
    }
    return {
      materialCode,
      materialName,
      unit,
      normPerSqm: lineForm.normPerSqm,
      unitRate: lineForm.unitPrice,
      wastePercent: lineForm.wastePercent,
    };
  };

  const saveLine = async () => {
    if (!selectedCatalogId || !selectedRevision) return;
    const request = validateInvestmentLine();
    if (!request) return;
    setLineSaving(true);
    setLineError(null);
    try {
      const { data } = editingLine
        ? await adminApi.updateInvestmentMaterialRateLine(
            selectedCatalogId,
            selectedRevision.id,
            editingLine.id,
            request,
          )
        : await adminApi.createInvestmentMaterialRateLine(
            selectedCatalogId,
            selectedRevision.id,
            request,
          );
      applyRevision(data);
      setLineOpen(false);
      toast({
        title: t(
          editingLine
            ? "materialRates.investmentLine.updated"
            : "materialRates.investmentLine.created",
        ),
      });
    } catch (err) {
      setLineError(apiErrorMessage(err));
    } finally {
      setLineSaving(false);
    }
  };

  const deleteLine = async () => {
    if (!selectedCatalogId || !selectedRevision || !deletingLine) return;
    setLineDeleting(true);
    setLineError(null);
    try {
      const { data } = await adminApi.deleteInvestmentMaterialRateLine(
        selectedCatalogId,
        selectedRevision.id,
        deletingLine.id,
      );
      applyRevision(data);
      setDeletingLine(null);
      toast({
        title: t("materialRates.investmentLine.deleted"),
      });
    } catch (err) {
      setLineError(apiErrorMessage(err));
    } finally {
      setLineDeleting(false);
    }
  };

  const canEditLines = canManage && selectedRevision?.status === "Draft";

  // NICON feedback row 26: every CRM list exports to Excel, including the rates of a version.
  const exportRevisionLines = () => {
    if (!selectedRevision) return;
    downloadCsv({
      filename: createCsvFilename(
        `material-rates-${selectedRevision.catalogCode}-v${selectedRevision.version}`,
      ),
      columns: [
        { header: t("materialRates.field.materialCode"), value: "materialCode" },
        { header: t("materialRates.field.materialName"), value: "materialName" },
        { header: t("materialRates.field.unit"), value: "unit" },
        { header: t("materialRates.field.normPerSqm"), value: "normPerSqm" },
        { header: t("materialRates.field.unitRate"), value: "unitRate" },
        { header: t("materialRates.field.wastePercent"), value: "wastePercent" },
        { header: t("materialRates.field.amountPerSqm"), value: "amountPerSqm" },
      ],
      rows: selectedRevision.lines,
    });
  };

  const completedSteps = [
    Boolean(selectedCatalog),
    Boolean(selectedRevision),
    Boolean(selectedRevision?.lines.length),
    selectedRevision?.status === "Approved" || selectedRevision?.status === "Retired",
  ];
  const currentStep = completedSteps.findIndex((complete) => !complete);
  const isTerminalRevision =
    selectedRevision?.status === "Rejected" || selectedRevision?.status === "Retired";
  const workflowSteps = [
    {
      icon: FileSpreadsheet,
      title: t("materialRates.workflow.catalog"),
      detail: t("materialRates.workflow.catalogHint"),
    },
    {
      icon: RefreshCw,
      title: t("materialRates.workflow.revision"),
      detail: t("materialRates.workflow.revisionHint"),
    },
    {
      icon: UploadCloud,
      title: t("materialRates.workflow.import"),
      detail: t("materialRates.workflow.importHint"),
    },
    {
      icon: ShieldCheck,
      title: t("materialRates.workflow.approve"),
      detail: t("materialRates.workflow.approveHint"),
    },
  ];
  const importErrorMessage = (item: CsvImportError) => {
    if (!item.messageKey) return item.message;
    const args = { ...(item.messageArgs ?? {}) };
    if (typeof args.field === "string" && IMPORT_FIELD_KEYS[args.field]) {
      args.field = t(IMPORT_FIELD_KEYS[args.field]);
    }
    return t(item.messageKey, args);
  };

  return (
    <AdminLayout>
      <div className="space-y-4" data-testid="material-rates-page">
        <PageHeader
          title={t("materialRates.title")}
          description={t("materialRates.subtitle")}
          actions={
            <>
              <Button
                variant="outline"
                data-testid="material-rates-download-package"
                onClick={() => void downloadTemplatePackage()}
              >
                <Download className="mr-1.5 h-4 w-4" />
                {t("materialRates.package.download")}
              </Button>
              {canManage && (
                <Button onClick={openCatalogForm}>
                  <Plus className="mr-1.5 h-4 w-4" />
                  {t("materialRates.catalog.new")}
                </Button>
              )}
            </>
          }
        />

        {quoteReturnTo && (
          <div
            className="flex flex-col gap-3 rounded-lg border border-primary/30 bg-primary/5 p-3 text-sm sm:flex-row sm:items-center sm:justify-between"
            data-testid="material-rates-quote-return"
          >
            <p>
              {t(
                selectedRevision?.status === "Approved"
                  ? "materialRates.quoteReturn.ready"
                  : "materialRates.quoteReturn.pending",
              )}
            </p>
            <Button
              size="sm"
              variant={selectedRevision?.status === "Approved" ? "default" : "outline"}
              asChild
            >
              <Link to={quoteReturnTo}>
                <ArrowLeft className="mr-1.5 h-4 w-4" />
                {t("materialRates.quoteReturn.action")}
              </Link>
            </Button>
          </div>
        )}

        <MaterialRatesNav active={"investment"} />

        <section
          className="erp-surface rounded-xl border border-t-[3px] border-t-warning/50 bg-card px-4 py-3.5"
          aria-label={t("materialRates.workflow.title")}
        >
          <div className="flex flex-wrap items-center gap-x-6 gap-y-2">
            <h2 className="text-sm font-semibold">{t("materialRates.workflow.title")}</h2>
            <ol className="grid grid-cols-2 gap-x-5 gap-y-2 sm:flex sm:flex-wrap">
              {workflowSteps.map((step, index) => {
                const complete = completedSteps[index];
                const active =
                  !isTerminalRevision &&
                  (currentStep === index ||
                    (currentStep === -1 && index === workflowSteps.length - 1));
                return (
                  <li
                    key={step.title}
                    title={step.detail}
                    data-testid={`material-rates-workflow-step-${index + 1}`}
                    data-state={complete ? "complete" : active ? "active" : "pending"}
                    className={cn(
                      "flex items-center gap-2 text-sm",
                      active ? "font-medium text-foreground" : "text-muted-foreground",
                    )}
                  >
                    <span
                      className={cn(
                        "flex h-6 w-6 shrink-0 items-center justify-center rounded-full border text-xs font-semibold",
                        complete
                          ? "border-success/40 bg-success-strong text-white"
                          : active
                            ? "border-primary bg-primary text-primary-foreground"
                            : "bg-muted",
                      )}
                    >
                      {complete ? <CheckCircle2 className="h-3.5 w-3.5" /> : index + 1}
                    </span>
                    {step.title}
                  </li>
                );
              })}
            </ol>
          </div>
        </section>

        <div className="grid gap-4 xl:grid-cols-[minmax(240px,300px)_minmax(0,1fr)]">
          <section className="space-y-3">
            {canManage && (
              <BulkActionBar
                selectedCount={selectedIds.size}
                bulkDeleting={bulkDeleting}
                onClear={() => {
                  clearSelection();
                  setBulkDeleteFailures([]);
                }}
                onBulkDelete={() => {
                  setBulkDeleteFailures([]);
                  void handleBulkDelete();
                }}
              />
            )}
            {bulkDeleteFailures.length > 0 && (
              <div
                data-testid="material-rates-bulk-delete-errors"
                className="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive"
                role="alert"
              >
                <p className="font-medium">{t("materialRates.catalog.bulkDeleteFailed")}</p>
                <ul className="mt-2 space-y-1">
                  {bulkDeleteFailures.map((failure) => (
                    <li key={failure.id}>
                      <span className="font-medium">{failure.name}:</span> {failure.message}
                    </li>
                  ))}
                </ul>
              </div>
            )}
            <div className="erp-surface self-start overflow-hidden rounded-xl border bg-card">
              <div className="border-b p-3">
                <div className="relative">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    aria-label={t("common.search")}
                    data-testid="material-rates-search"
                    value={search}
                    onChange={(event) => setSearch(event.target.value)}
                    className="pl-9"
                    placeholder={t("materialRates.catalog.search")}
                  />
                </div>
                <label className="mt-3 flex items-center gap-2 text-sm text-muted-foreground">
                  <Checkbox
                    data-testid="material-rates-include-inactive"
                    aria-label={t("materialRates.catalog.includeInactive")}
                    checked={includeInactive}
                    onCheckedChange={(value) => setIncludeInactive(value === true)}
                  />
                  {t("materialRates.catalog.includeInactive")}
                </label>
                {canManage && catalogs.length > 0 && (
                  <label className="mt-3 flex items-center gap-2 border-t pt-3 text-sm text-muted-foreground">
                    <Checkbox
                      data-testid="material-rates-select-all"
                      aria-label={t("common.selectAll")}
                      checked={
                        allVisibleSelected ? true : someVisibleSelected ? "indeterminate" : false
                      }
                      onCheckedChange={(value) => toggleAllVisible(value === true)}
                    />
                    {allVisibleSelected ? t("common.deselectAll") : t("common.selectAll")}
                  </label>
                )}
              </div>
              {loading ? (
                <PageLoading />
              ) : error ? (
                <PageError message={error} onRetry={() => void loadCatalogs()} />
              ) : catalogs.length === 0 ? (
                <div className="bg-blueprint-grid px-4 py-10 text-center">
                  <div className="mx-auto flex h-11 w-11 items-center justify-center rounded-xl border border-border/80 bg-card">
                    <FileSpreadsheet className="h-5 w-5 text-warning-strong" />
                  </div>
                  <p className="mt-3 text-sm font-semibold text-foreground">
                    {t("materialRates.catalog.empty")}
                  </p>
                  <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
                    {t("materialRates.catalog.emptyHint")}
                  </p>
                </div>
              ) : (
                <div className="divide-y divide-border/70">
                  {catalogs.map((catalog) => (
                    <div
                      key={catalog.id}
                      className={cn(
                        "flex items-start gap-3 px-3 py-3 transition-colors hover:bg-info-soft",
                        selectedCatalogId === catalog.id &&
                          "border-l-[3px] border-l-warning/50 bg-warning-soft",
                      )}
                    >
                      {canManage && (
                        <Checkbox
                          className="mt-0.5 shrink-0"
                          data-testid={`material-rates-select-${catalog.id}`}
                          aria-label={`${t("common.selectItem")} · ${catalog.name}`}
                          checked={selectedIds.has(catalog.id)}
                          onCheckedChange={(value) => toggleOne(catalog.id, value === true)}
                        />
                      )}
                      <button
                        type="button"
                        onClick={() => setSelectedCatalogId(catalog.id)}
                        className="min-w-0 flex-1 text-left"
                      >
                        <div className="flex items-start justify-between gap-2">
                          <div className="min-w-0">
                            <p className="break-words font-semibold text-foreground">
                              {catalog.name}
                            </p>
                            <p className="mt-1 flex items-center gap-1.5 text-xs text-muted-foreground">
                              <span className="rounded border border-warning/30 bg-warning-soft px-1.5 py-0.5 font-mono text-[11px] font-semibold text-warning-strong">
                                {catalog.code}
                              </span>
                              <span className="font-mono text-[11px]">{catalog.currency}</span>
                            </p>
                          </div>
                          {!catalog.isActive && (
                            <Badge variant="secondary">{t("materialRates.catalog.inactive")}</Badge>
                          )}
                        </div>
                        <p className="mt-2 font-mono text-xs tabular-nums text-muted-foreground">
                          {t("materialRates.catalog.revisionCount", {
                            count: catalog.revisionCount,
                          })}
                        </p>
                      </button>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </section>

          <section className="min-w-0 space-y-3">
            {selectedCatalog ? (
              <>
                <div className="erp-surface flex flex-col gap-2 rounded-xl border border-t-[3px] border-t-warning/50 bg-card p-5 sm:flex-row sm:items-start sm:justify-between">
                  <div>
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-semibold text-warning-strong">
                        {selectedCatalog.code}
                      </span>
                      <span className="font-mono text-xs text-muted-foreground">
                        {selectedCatalog.currency}
                      </span>
                    </div>
                    <h2 className="mt-1.5 text-base font-semibold tracking-tight text-foreground">
                      {selectedCatalog.name}
                    </h2>
                    {selectedCatalog.description && (
                      <p className="mt-1.5 text-sm text-muted-foreground">
                        {selectedCatalog.description}
                      </p>
                    )}
                  </div>
                  {canManage && (
                    <div className="flex flex-wrap gap-2">
                      <Button
                        size="sm"
                        variant="outline"
                        data-testid="material-rates-edit-catalog"
                        onClick={openCatalogEdit}
                      >
                        <Pencil className="mr-1 h-4 w-4" />
                        {t("common.edit")}
                      </Button>
                      <Button
                        size="sm"
                        variant="destructiveOutline"
                        data-testid="material-rates-delete-catalog"
                        onClick={() => {
                          setDeleteCatalogError(null);
                          setDeleteCatalogOpen(true);
                        }}
                      >
                        <Trash2 className="mr-1 h-4 w-4" />
                        {t("materialRates.catalog.delete")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        data-testid="material-rates-new-revision"
                        onClick={() => {
                          setEffectiveFrom(today());
                          setEffectiveTo("");
                          setRevisionNote("");
                          setFormError(null);
                          setRevisionOpen(true);
                        }}
                      >
                        <Plus className="mr-1 h-4 w-4" />
                        {t("materialRates.revision.new")}
                      </Button>
                    </div>
                  )}
                </div>

                {revisionLoading ? (
                  <PageLoading />
                ) : revisions.length === 0 ? (
                  <div className="erp-surface bg-blueprint-grid rounded-xl border bg-card px-4 py-10 text-center">
                    <div className="mx-auto flex h-11 w-11 items-center justify-center rounded-xl border border-border/80 bg-card">
                      <RefreshCw className="h-5 w-5 text-warning-strong" />
                    </div>
                    <p className="mt-3 text-sm font-semibold">
                      {t("materialRates.revision.empty")}
                    </p>
                    <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
                      {t("materialRates.revision.emptyHint")}
                    </p>
                    {canManage && (
                      <Button
                        size="sm"
                        className="mt-4"
                        onClick={() => {
                          setEffectiveFrom(today());
                          setEffectiveTo("");
                          setRevisionNote("");
                          setFormError(null);
                          setRevisionOpen(true);
                        }}
                      >
                        <Plus className="mr-1 h-4 w-4" />
                        {t("materialRates.revision.new")}
                      </Button>
                    )}
                  </div>
                ) : (
                  <div className="grid items-start gap-3 2xl:grid-cols-[260px_minmax(0,1fr)]">
                    <div className="erp-surface self-start divide-y divide-border/70 overflow-hidden rounded-xl border bg-card">
                      {revisions.map((revision) => (
                        <button
                          key={revision.id}
                          type="button"
                          onClick={() => {
                            setSelectedRevision(revision);
                            setImportErrors([]);
                            setPendingImportFile(null);
                            setImportedCount(null);
                          }}
                          className={cn(
                            "w-full px-3.5 py-3 text-left transition-colors hover:bg-info-soft",
                            selectedRevision?.id === revision.id &&
                              "border-l-[3px] border-l-warning/50 bg-warning-soft",
                          )}
                        >
                          <div className="flex items-center justify-between gap-2">
                            <span className="rounded border border-border bg-workspace px-1.5 py-0.5 font-mono text-xs font-semibold text-foreground">
                              V{revision.version}
                            </span>
                            <Badge variant="outline" className={STATUS_STYLES[revision.status]}>
                              {t(`materialRates.status.${revision.status}`)}
                            </Badge>
                          </div>
                          <p className="mt-2 font-mono text-xs tabular-nums text-muted-foreground">
                            {revision.effectiveFrom} → {revision.effectiveTo || "∞"}
                          </p>
                          <p className="mt-1 font-mono text-sm font-semibold tabular-nums text-foreground">
                            {formatMoney(revision.totalRatePerSqm, revision.currency)}
                            /m²
                          </p>
                        </button>
                      ))}
                    </div>
                    {selectedRevision && selectedRevision.catalogId === selectedCatalog.id && (
                      <div className="erp-surface min-w-0 divide-y divide-border/70 overflow-hidden rounded-xl border bg-card">
                        <div className="space-y-2 px-5 py-4">
                          <div className="flex flex-wrap items-start justify-between gap-2">
                            <div>
                              <h3 className="flex items-center gap-2 font-semibold text-foreground">
                                <span>{t("materialRates.revision.version")}</span>
                                <span className="rounded border border-border bg-workspace px-1.5 py-0.5 font-mono text-xs font-semibold text-foreground">
                                  V{selectedRevision.version}
                                </span>
                              </h3>
                              <p className="mt-1 font-mono text-xs tabular-nums text-muted-foreground">
                                {selectedRevision.effectiveFrom} →{" "}
                                {selectedRevision.effectiveTo || "∞"}
                              </p>
                            </div>
                            <div className="rounded-lg border border-info/30 bg-info-soft px-3 py-1.5 text-right">
                              <p className="text-[11px] font-medium text-muted-foreground">
                                {t("materialRates.revision.totalRate")}
                              </p>
                              <p className="font-mono text-lg font-semibold tabular-nums text-foreground">
                                {formatMoney(
                                  selectedRevision.totalRatePerSqm,
                                  selectedRevision.currency,
                                )}
                                /m²
                              </p>
                            </div>
                          </div>
                          {selectedRevision.note && (
                            <p className="text-sm">{selectedRevision.note}</p>
                          )}
                          {selectedRevision.decisionNote && (
                            <p className="rounded bg-muted p-2 text-xs">
                              {selectedRevision.decisionNote}
                            </p>
                          )}
                          {isTerminalRevision && (
                            <div
                              className="flex gap-2 text-sm text-muted-foreground"
                              data-testid="material-rates-terminal-hint"
                            >
                              <Info className="mt-0.5 h-4 w-4 shrink-0 text-muted-foreground" />
                              <span>{t("materialRates.revision.terminalHint")}</span>
                            </div>
                          )}
                        </div>

                        <>
                          {canEditLines && (
                            <section
                              className="flex flex-col gap-3 px-4 py-4 sm:flex-row sm:items-center sm:justify-between"
                              data-testid="material-rates-manual-entry"
                            >
                              <div>
                                <h4 className="text-sm font-semibold flex items-center gap-2">
                                  {t("materialRates.investmentLine.manageTitle")}
                                  <InfoTip>{t("materialRates.line.manageHint")}</InfoTip>
                                </h4>
                              </div>
                              <Button
                                size="sm"
                                className="shrink-0"
                                variant="outline"
                                data-testid="material-rates-line-add"
                                onClick={openNewLine}
                              >
                                <Plus className="mr-1.5 h-4 w-4" />
                                {t("materialRates.investmentLine.add")}
                              </Button>
                            </section>
                          )}

                          {canManage && selectedRevision.status === "Draft" && (
                            <section className="px-4 py-4">
                              <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                                <div>
                                  <h4 className="flex items-center gap-2 text-sm font-semibold">
                                    <FileSpreadsheet className="h-4 w-4 text-muted-foreground" />
                                    {t("materialRates.import.title")}
                                    <InfoTip>{t("materialRates.import.packageHint")}</InfoTip>
                                  </h4>
                                </div>
                                <Button
                                  size="sm"
                                  variant="outline"
                                  onClick={() => void downloadTemplatePackage()}
                                >
                                  <Download className="mr-1.5 h-4 w-4" />
                                  {t("materialRates.package.download")}
                                </Button>
                              </div>
                              <Label
                                className="bg-blueprint-grid relative mt-3 flex min-h-24 cursor-pointer flex-col items-center justify-center rounded-xl border border-dashed border-border px-4 py-5 text-center transition-colors hover:border-warning/50 hover:bg-warning-soft"
                                onDragOver={(event) => event.preventDefault()}
                                onDrop={(event) => {
                                  event.preventDefault();
                                  selectImportFile(event.dataTransfer.files?.[0] ?? null);
                                }}
                              >
                                <UploadCloud className="h-5 w-5 text-muted-foreground" />
                                <span className="mt-2 text-sm font-medium">
                                  {t("materialRates.import.select")}
                                </span>
                                <span className="mt-1 text-xs text-muted-foreground">
                                  {t("materialRates.import.requirements")}
                                </span>
                                <Input
                                  type="file"
                                  accept=".xlsx,.csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,text/csv"
                                  className="sr-only"
                                  data-testid="material-rates-import-file"
                                  disabled={importing}
                                  onChange={(event) => {
                                    selectImportFile(event.target.files?.[0] ?? null);
                                    event.target.value = "";
                                  }}
                                />
                              </Label>
                              {pendingImportFile && (
                                <div
                                  className="mt-3 flex flex-col gap-3 rounded-md border bg-background p-3 sm:flex-row sm:items-center sm:justify-between"
                                  data-testid="material-rates-selected-file"
                                >
                                  <div className="flex min-w-0 flex-1 items-center gap-2">
                                    <FileCheck2 className="h-5 w-5 shrink-0 text-success-strong" />
                                    <div className="min-w-0 flex-1">
                                      <p className="break-all text-sm font-medium">
                                        {pendingImportFile.name}
                                      </p>
                                      <p className="text-xs text-muted-foreground">
                                        {formatFileSize(pendingImportFile.size)}
                                      </p>
                                    </div>
                                  </div>
                                  <Button
                                    size="sm"
                                    data-testid="material-rates-import-review"
                                    onClick={() => setImportConfirmOpen(true)}
                                    disabled={importing}
                                  >
                                    <UploadCloud className="mr-1.5 h-4 w-4" />
                                    {t("materialRates.import.confirmAction")}
                                  </Button>
                                </div>
                              )}
                              <div className="mt-3 flex gap-2 text-xs leading-relaxed text-muted-foreground">
                                <Info className="mt-0.5 h-4 w-4 shrink-0" />
                                <span>{t("materialRates.import.replaceWarning")}</span>
                              </div>
                            </section>
                          )}

                          {importedCount !== null && (
                            <div className="mx-4 my-3 flex flex-col gap-3 rounded-md border border-success/40 bg-success-soft p-3 text-success-strong dark:border-success/40 dark:bg-success/30 sm:flex-row sm:items-center sm:justify-between">
                              <div className="flex gap-2">
                                <CheckCircle2 className="mt-0.5 h-5 w-5 shrink-0" />
                                <div>
                                  <p className="text-sm font-semibold">
                                    {t("materialRates.import.result", { count: importedCount })}
                                  </p>
                                  <p className="text-xs">{t("materialRates.import.nextStep")}</p>
                                </div>
                              </div>
                              <p className="whitespace-nowrap text-sm font-semibold">
                                {formatMoney(
                                  selectedRevision.totalRatePerSqm,
                                  selectedRevision.currency,
                                )}
                                /m²
                              </p>
                            </div>
                          )}

                          <div className="flex flex-wrap items-center gap-2 px-4 py-3">
                            {canApprove && selectedRevision.status === "Draft" && (
                              <>
                                <Button
                                  size="sm"
                                  data-testid="material-rates-approve"
                                  disabled={selectedRevision.lines.length === 0}
                                  title={
                                    selectedRevision.lines.length === 0
                                      ? t("materialRates.action.approveDisabled")
                                      : undefined
                                  }
                                  onClick={() => {
                                    setDecision("approve");
                                    setDecisionNote("");
                                    setFormError(null);
                                  }}
                                >
                                  <CheckCircle2 className="mr-1 h-4 w-4" />
                                  {t("materialRates.action.approve")}
                                </Button>
                                <Button
                                  size="sm"
                                  variant="outline"
                                  onClick={() => {
                                    setDecision("reject");
                                    setDecisionNote("");
                                    setFormError(null);
                                  }}
                                >
                                  <XCircle className="mr-1 h-4 w-4" />
                                  {t("materialRates.action.reject")}
                                </Button>
                              </>
                            )}
                            {selectedRevision.status === "Approved" &&
                              selectedCatalog.isActive &&
                              canViewQuotes && (
                                <Button size="sm" variant="outline" asChild>
                                  <Link to="/admin/quotes" data-testid="material-rates-open-quotes">
                                    {t("materialRates.quote.open")}
                                    <ArrowRight className="ml-1.5 h-4 w-4" />
                                  </Link>
                                </Button>
                              )}
                            {selectedRevision.status === "Approved" && (
                              <p className="basis-full text-xs text-muted-foreground">
                                {selectedCatalog.isActive
                                  ? t("materialRates.quote.hint")
                                  : t("materialRates.quote.inactiveHint")}
                              </p>
                            )}
                          </div>

                          {importErrors.length > 0 && (
                            <div className="mx-4 my-3 rounded-md border border-destructive/30 bg-destructive/5 p-3">
                              <p className="mb-2 text-sm font-medium text-destructive">
                                {t("materialRates.import.errors")}
                              </p>
                              <ul className="space-y-1 text-xs text-destructive">
                                {importErrors.map((item, index) => (
                                  <li key={`${item.row}-${item.column}-${index}`}>
                                    {item.row
                                      ? t("materialRates.import.errorLocation", {
                                          row: item.row,
                                          column: item.column ?? "—",
                                        })
                                      : ""}{" "}
                                    {importErrorMessage(item)}
                                  </li>
                                ))}
                              </ul>
                            </div>
                          )}

                          {selectedRevision.lines.length === 0 ? (
                            <p className="px-4 py-6 text-center text-sm text-muted-foreground">
                              {t("materialRates.lines.empty")}
                            </p>
                          ) : (
                            <>
                              <div className="flex justify-end px-4 py-2">
                                <AdminExportButton onClick={exportRevisionLines} />
                              </div>
                              <div className="hidden overflow-x-auto md:block">
                                <table className="w-full min-w-[540px] divide-y text-sm [&_td:not(:first-child)]:border-l [&_th:not(:first-child)]:border-l">
                                  <thead className="bg-workspace/90 text-[11px] font-semibold text-muted-foreground">
                                    <tr>
                                      <th className="px-4 py-2 text-left">
                                        {t("materialRates.field.materialCode")}
                                      </th>
                                      <th className="px-4 py-2 text-left">
                                        {t("materialRates.field.materialName")}
                                      </th>
                                      <th className="px-4 py-2 text-left">
                                        {t("materialRates.field.unit")}
                                      </th>
                                      <>
                                        <th className="px-4 py-2 text-right">
                                          {t("materialRates.field.normPerSqm")}
                                        </th>
                                        <th className="px-4 py-2 text-right">
                                          {t("materialRates.field.unitRate")}
                                        </th>
                                        <th className="px-4 py-2 text-right">
                                          {t("materialRates.field.wastePercent")}
                                        </th>
                                        <th className="px-4 py-2 text-right">
                                          {t("materialRates.field.amountPerSqm")}
                                        </th>
                                      </>
                                      {canEditLines && (
                                        <th className="px-4 py-2 text-right">
                                          {t("materialRates.line.actions")}
                                        </th>
                                      )}
                                    </tr>
                                  </thead>
                                  <tbody className="divide-y">
                                    {selectedRevision.lines.map((line) => (
                                      <tr
                                        key={line.id}
                                        data-testid={`material-rates-line-${line.id}`}
                                      >
                                        <td className="whitespace-nowrap px-4 py-2 font-mono text-xs font-medium text-warning-strong">
                                          {line.materialCode}
                                        </td>
                                        <td className="px-4 py-2 font-medium text-foreground">
                                          {line.materialName}
                                        </td>
                                        <td className="px-4 py-2 text-muted-foreground">
                                          {line.unit}
                                        </td>
                                        <>
                                          <td className="whitespace-nowrap px-4 py-2 text-right font-mono text-xs tabular-nums">
                                            {groupNumber(line.normPerSqm)}
                                          </td>
                                          <td className="whitespace-nowrap px-4 py-2 text-right font-mono text-xs tabular-nums">
                                            {formatMoney(line.unitRate, selectedRevision.currency)}
                                          </td>
                                          <td className="whitespace-nowrap px-4 py-2 text-right font-mono text-xs tabular-nums">
                                            {line.wastePercent}%
                                          </td>
                                          <td className="whitespace-nowrap px-4 py-2 text-right font-mono font-semibold tabular-nums text-foreground">
                                            {formatMoney(
                                              line.amountPerSqm,
                                              selectedRevision.currency,
                                            )}
                                          </td>
                                        </>
                                        {canEditLines && (
                                          <td className="px-4 py-2">
                                            <div className="flex justify-end gap-1">
                                              <Button
                                                size="icon"
                                                variant="ghost"
                                                data-testid={`material-rates-line-edit-${line.id}`}
                                                aria-label={`${t("common.edit")} ${line.materialName}`}
                                                onClick={() => openEditLine(line)}
                                              >
                                                <Pencil className="h-4 w-4" />
                                              </Button>
                                              <Button
                                                size="icon"
                                                variant="ghost"
                                                className="text-destructive hover:text-destructive"
                                                data-testid={`material-rates-line-delete-${line.id}`}
                                                aria-label={`${t("materialRates.line.delete")} ${line.materialName}`}
                                                onClick={() => {
                                                  setLineError(null);
                                                  setDeletingLine(line);
                                                }}
                                              >
                                                <Trash2 className="h-4 w-4" />
                                              </Button>
                                            </div>
                                          </td>
                                        )}
                                      </tr>
                                    ))}
                                  </tbody>
                                </table>
                              </div>
                              <ul className="divide-y border-t md:hidden">
                                {selectedRevision.lines.map((line) => (
                                  <li
                                    key={line.id}
                                    className="px-4 py-3 text-sm"
                                    data-testid={`material-rates-line-card-${line.id}`}
                                  >
                                    <div className="flex justify-between gap-2">
                                      <span className="font-medium">{line.materialName}</span>
                                      <span className="font-semibold">
                                        {formatMoney(line.amountPerSqm, selectedRevision.currency)}
                                      </span>
                                    </div>
                                    <p className="text-xs text-muted-foreground">
                                      {`${line.materialCode} · ${groupNumber(line.normPerSqm)} ${line.unit}/m² · ${formatMoney(line.unitRate, selectedRevision.currency)} · ${line.wastePercent}%`}
                                    </p>
                                    {canEditLines && (
                                      <div className="mt-3 flex justify-end gap-2 border-t pt-2">
                                        <Button
                                          size="sm"
                                          variant="outline"
                                          onClick={() => openEditLine(line)}
                                        >
                                          <Pencil className="mr-1 h-4 w-4" />
                                          {t("common.edit")}
                                        </Button>
                                        <Button
                                          size="sm"
                                          variant="outline"
                                          className="text-destructive hover:text-destructive"
                                          onClick={() => {
                                            setLineError(null);
                                            setDeletingLine(line);
                                          }}
                                        >
                                          <Trash2 className="mr-1 h-4 w-4" />
                                          {t("materialRates.line.delete")}
                                        </Button>
                                      </div>
                                    )}
                                  </li>
                                ))}
                              </ul>
                            </>
                          )}
                        </>
                      </div>
                    )}
                  </div>
                )}
              </>
            ) : (
              !loading && (
                <div
                  data-testid="material-rates-empty-detail"
                  className="erp-surface bg-blueprint-grid flex min-h-72 flex-col items-center justify-center gap-3 rounded-xl border bg-card p-8 text-center text-sm text-muted-foreground"
                >
                  <div className="flex h-11 w-11 items-center justify-center rounded-xl border border-border/80 bg-card">
                    <FileSpreadsheet className="h-5 w-5 text-warning-strong" />
                  </div>
                  <p className="max-w-xs font-medium text-foreground">
                    {t("materialRates.catalog.select")}
                  </p>
                </div>
              )
            )}
          </section>
        </div>
      </div>

      <Dialog open={catalogOpen} onOpenChange={setCatalogOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(editingCatalogId ? "materialRates.catalog.edit" : "materialRates.catalog.new")}
            </DialogTitle>
            <DialogDescription>{t("materialRates.catalog.formHint")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <FieldScope>
              <Label>{t("materialRates.catalog.code")} *</Label>
              <Input
                data-testid="material-rates-catalog-code"
                maxLength={50}
                value={catalogForm.code}
                onChange={(event) => setCatalogForm({ ...catalogForm, code: event.target.value })}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("materialRates.catalog.name")} *</Label>
              <Input
                data-testid="material-rates-catalog-name"
                maxLength={200}
                value={catalogForm.name}
                onChange={(event) => setCatalogForm({ ...catalogForm, name: event.target.value })}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("materialRates.catalog.currency")}</Label>
              <p className="pt-2 text-sm font-medium">{getActiveCurrency()}</p>
            </FieldScope>
            <FieldScope>
              <Label>{t("materialRates.catalog.description")}</Label>
              <Textarea
                data-testid="material-rates-catalog-description"
                maxLength={1000}
                value={catalogForm.description ?? ""}
                onChange={(event) =>
                  setCatalogForm({ ...catalogForm, description: event.target.value })
                }
              />
            </FieldScope>
            <Label className="flex items-center gap-2">
              <Checkbox
                data-testid="material-rates-catalog-active"
                checked={catalogForm.isActive}
                onCheckedChange={(value) =>
                  setCatalogForm({ ...catalogForm, isActive: value === true })
                }
              />
              {t("materialRates.catalog.active")}
            </Label>
            {formError && <p className="text-sm text-destructive">{formError}</p>}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCatalogOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="material-rates-catalog-save"
              onClick={() => void saveCatalog()}
              disabled={catalogSaving}
            >
              {catalogSaving && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={revisionOpen} onOpenChange={setRevisionOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("materialRates.revision.new")}</DialogTitle>
            <DialogDescription>{selectedCatalog?.name}</DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <FieldScope>
                <Label>{t("materialRates.revision.effectiveFrom")} *</Label>
                <Input
                  data-testid="material-rates-effective-from"
                  type="date"
                  value={effectiveFrom}
                  onChange={(event) => setEffectiveFrom(event.target.value)}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("materialRates.revision.effectiveTo")}</Label>
                <Input
                  data-testid="material-rates-effective-to"
                  type="date"
                  value={effectiveTo}
                  min={effectiveFrom}
                  onChange={(event) => setEffectiveTo(event.target.value)}
                />
              </FieldScope>
            </div>
            <FieldScope>
              <Label>{t("materialRates.revision.note")}</Label>
              <Textarea
                data-testid="material-rates-revision-note"
                maxLength={1000}
                value={revisionNote}
                onChange={(event) => setRevisionNote(event.target.value)}
              />
            </FieldScope>
            {formError && <p className="text-sm text-destructive">{formError}</p>}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setRevisionOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="material-rates-revision-save"
              onClick={() => void createRevision()}
              disabled={revisionSaving}
            >
              {revisionSaving && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={importConfirmOpen} onOpenChange={setImportConfirmOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("materialRates.import.confirmTitle")}</DialogTitle>
            <DialogDescription>
              {t("materialRates.import.confirmDescription", {
                file: pendingImportFile?.name ?? "",
                version: selectedRevision?.version ?? "",
              })}
            </DialogDescription>
          </DialogHeader>
          <div className="rounded-md border border-warning/70 bg-warning-soft p-3 text-sm leading-relaxed text-warning-strong dark:border-warning/40 dark:bg-warning/30">
            {t("materialRates.import.replaceWarning")}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setImportConfirmOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="material-rates-import-confirm"
              onClick={() => void importCsv()}
              disabled={importing}
            >
              {importing && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("materialRates.import.confirmAction")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={deleteCatalogOpen}
        onOpenChange={(open) => {
          if (!deleteCatalogBusy) setDeleteCatalogOpen(open);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("materialRates.catalog.deleteTitle")}</DialogTitle>
            <DialogDescription>
              {t("materialRates.catalog.deleteConfirm", { name: selectedCatalog?.name ?? "" })}
            </DialogDescription>
          </DialogHeader>
          <div className="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
            {t("materialRates.catalog.deleteWarning")}
          </div>
          {deleteCatalogError && (
            <p className="text-sm text-destructive" data-testid="material-rates-delete-error">
              {deleteCatalogError}
            </p>
          )}
          <DialogFooter>
            <Button
              variant="outline"
              onClick={() => setDeleteCatalogOpen(false)}
              disabled={deleteCatalogBusy}
            >
              {t("common.cancel")}
            </Button>
            <Button
              variant="destructive"
              data-testid="material-rates-delete-confirm"
              onClick={() => void deleteSelectedCatalog()}
              disabled={deleteCatalogBusy}
            >
              {deleteCatalogBusy && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("materialRates.catalog.delete")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={lineOpen}
        onOpenChange={(open) => {
          if (!lineSaving) setLineOpen(open);
        }}
      >
        <DialogContent className="sm:max-w-2xl">
          <DialogHeader>
            <DialogTitle>
              {t(
                editingLine
                  ? "materialRates.investmentLine.edit"
                  : "materialRates.investmentLine.add",
              )}
            </DialogTitle>
            <DialogDescription>{t("materialRates.investmentLine.formHint")}</DialogDescription>
          </DialogHeader>
          <div className="grid gap-4 sm:grid-cols-2">
            <div>
              <Label htmlFor="material-rate-line-code">
                {t("materialRates.field.materialCode")} *
              </Label>
              <Input
                id="material-rate-line-code"
                data-testid="material-rates-line-code"
                maxLength={50}
                autoFocus
                value={lineForm.itemCode}
                onChange={(event) => setLineForm({ ...lineForm, itemCode: event.target.value })}
                placeholder={"VL-XM-PC40"}
              />
            </div>
            <div>
              <Label htmlFor="material-rate-line-unit">{t("materialRates.field.unit")} *</Label>
              <Input
                id="material-rate-line-unit"
                data-testid="material-rates-line-unit"
                maxLength={30}
                value={lineForm.unit}
                onChange={(event) => setLineForm({ ...lineForm, unit: event.target.value })}
                placeholder={"kg"}
              />
            </div>
            <div className="sm:col-span-2">
              <Label htmlFor="material-rate-line-name">
                {t("materialRates.field.materialName")} *
              </Label>
              <Input
                id="material-rate-line-name"
                data-testid="material-rates-line-name"
                maxLength={200}
                value={lineForm.itemName}
                onChange={(event) => setLineForm({ ...lineForm, itemName: event.target.value })}
                placeholder={t("materialRates.investmentLine.nameExample")}
              />
            </div>
            <div>
              <Label htmlFor="material-rate-line-norm">
                {t("materialRates.field.normPerSqm")} *
              </Label>
              <Input
                id="material-rate-line-norm"
                data-testid="material-rates-line-norm"
                type="number"
                inputMode="decimal"
                min="0.000001"
                max="999999999999.999999"
                step="0.000001"
                value={lineForm.normPerSqm}
                onChange={(event) => setLineForm({ ...lineForm, normPerSqm: event.target.value })}
                placeholder="2.500000"
              />
              <p className="mt-1 text-xs text-muted-foreground">
                {t("materialRates.investmentLine.normHint")}
              </p>
            </div>
            <div>
              <Label htmlFor="material-rate-line-price">
                {t("materialRates.field.unitRate")} *
              </Label>
              <Input
                id="material-rate-line-price"
                data-testid="material-rates-line-price"
                type="number"
                inputMode="decimal"
                min="0"
                max={"99999999999999.9999"}
                step={"0.0001"}
                value={lineForm.unitPrice}
                onChange={(event) => setLineForm({ ...lineForm, unitPrice: event.target.value })}
                placeholder={"15,000.2500"}
              />
              <p className="mt-1 text-xs text-muted-foreground">
                {t("materialRates.investmentLine.rateHint")}
              </p>
            </div>
            <div>
              <Label htmlFor="material-rate-line-waste">
                {t("materialRates.field.wastePercent")} *
              </Label>
              <Input
                id="material-rate-line-waste"
                data-testid="material-rates-line-waste"
                type="number"
                inputMode="decimal"
                min="0"
                max="100"
                step="0.0001"
                value={lineForm.wastePercent}
                onChange={(event) => setLineForm({ ...lineForm, wastePercent: event.target.value })}
                placeholder="5.0000"
              />
              <p className="mt-1 text-xs text-muted-foreground">
                {t("materialRates.investmentLine.wasteHint")}
              </p>
            </div>
          </div>
          {lineError && (
            <p
              className="text-sm text-destructive"
              role="alert"
              data-testid="material-rates-line-error"
            >
              {lineError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setLineOpen(false)} disabled={lineSaving}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="material-rates-line-save"
              onClick={() => void saveLine()}
              disabled={lineSaving}
            >
              {lineSaving && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={deletingLine !== null}
        onOpenChange={(open) => {
          if (!open && !lineDeleting) setDeletingLine(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("materialRates.investmentLine.deleteTitle")}</DialogTitle>
            <DialogDescription>
              {t("materialRates.investmentLine.deleteConfirm", {
                name: deletingLine?.materialName ?? "",
              })}
            </DialogDescription>
          </DialogHeader>
          <div className="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
            {t("materialRates.investmentLine.deleteWarning")}
          </div>
          {lineError && (
            <p className="text-sm text-destructive" role="alert">
              {lineError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDeletingLine(null)} disabled={lineDeleting}>
              {t("common.cancel")}
            </Button>
            <Button
              variant="destructive"
              data-testid="material-rates-line-delete-confirm"
              onClick={() => void deleteLine()}
              disabled={lineDeleting}
            >
              {lineDeleting && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("materialRates.line.delete")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={decision !== null} onOpenChange={(open) => !open && setDecision(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{decision && t(`materialRates.action.${decision}`)}</DialogTitle>
            <DialogDescription>{t("materialRates.action.decisionHint")}</DialogDescription>
          </DialogHeader>
          <FieldScope>
            <Label>
              {t("materialRates.revision.decisionNote")}
              {decision === "reject" ? " *" : ""}
            </Label>
            <Textarea
              maxLength={1000}
              value={decisionNote}
              onChange={(event) => setDecisionNote(event.target.value)}
            />
          </FieldScope>
          {formError && <p className="text-sm text-destructive">{formError}</p>}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDecision(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="material-rates-decision-confirm"
              onClick={() => void runDecision()}
              disabled={decisionBusy}
            >
              {decisionBusy && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("common.confirm")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

export default AdminMaterialRates;
