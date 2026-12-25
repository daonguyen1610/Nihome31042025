import { useConfirm } from "@/components/ui/confirmation";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { Plus, Search as SearchIcon, Pencil, Trash2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageLoading } from "@/components/PageState";
import { ListPanelFrame, PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { StatusPill } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import {
  adminApi,
  type EmploymentTypeResponse,
  type RecruitmentDropdownOptionResponse,
} from "@/services/adminApi";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { usePermissions } from "@/hooks/usePermissions";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { groupNumber } from "@/lib/numberFormat";

type Tab = "employment" | "experience" | "benefit";

type EmpTypeFormData = { code: string; name: string; isActive: boolean; sortOrder: number };
type DropdownFormData = { code: string; name: string; isActive: boolean; sortOrder: number };

const emptyEmp: EmpTypeFormData = { code: "", name: "", isActive: true, sortOrder: 0 };
const emptyDrop: DropdownFormData = { code: "", name: "", isActive: true, sortOrder: 0 };

function getErrorMessage(error: unknown) {
  if (
    typeof error === "object" &&
    error !== null &&
    "response" in error &&
    typeof (error as { response?: { data?: { detail?: string; message?: string } } }).response ===
      "object"
  ) {
    const data = (error as { response: { data?: { detail?: string; message?: string } } }).response
      ?.data;
    return data?.detail ?? data?.message;
  }
  return undefined;
}

const EmploymentTypes = () => {
  const confirmAction = useConfirm();
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [activeTab, setActiveTab] = useState<Tab>("employment");

  // --- Employment types state ---
  const [empItems, setEmpItems] = useState<EmploymentTypeResponse[]>([]);
  const [empQ, setEmpQ] = useState("");
  const [empLoading, setEmpLoading] = useState(true);
  const [empSubmitting, setEmpSubmitting] = useState(false);
  const [empEditingId, setEmpEditingId] = useState<number | null>(null);
  const [empForm, setEmpForm] = useState<EmpTypeFormData>(emptyEmp);

  // --- Dropdown options state (experience-level + benefit) ---
  const [dropItems, setDropItems] = useState<RecruitmentDropdownOptionResponse[]>([]);
  const [dropQ, setDropQ] = useState("");
  const [dropLoading, setDropLoading] = useState(false);
  const [dropSubmitting, setDropSubmitting] = useState(false);
  const [dropEditingId, setDropEditingId] = useState<number | null>(null);
  const [dropForm, setDropForm] = useState<DropdownFormData>(emptyDrop);

  const dropType = activeTab === "experience" ? "experience-level" : "benefit";

  // --- Loaders ---
  const loadEmp = useCallback(async () => {
    setEmpLoading(true);
    try {
      const res = await adminApi.getEmploymentTypes(true);
      setEmpItems(res.data);
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setEmpLoading(false);
    }
  }, [t, toast]);

  const loadDrop = useCallback(
    async (type: string) => {
      setDropLoading(true);
      try {
        const res = await adminApi.getRecruitmentDropdownOptions(type, true);
        setDropItems(res.data);
      } catch {
        toast({ title: t("common.error"), variant: "destructive" });
      } finally {
        setDropLoading(false);
      }
    },
    [t, toast],
  );

  useEffect(() => {
    loadEmp();
  }, [loadEmp]);

  useEffect(() => {
    if (activeTab !== "employment") {
      loadDrop(activeTab === "experience" ? "experience-level" : "benefit");
      setDropEditingId(null);
      setDropForm(emptyDrop);
      setDropQ("");
    }
  }, [activeTab, loadDrop]);

  // --- Filtered lists ---
  const filteredEmp = useMemo(() => {
    const q = empQ.trim().toLowerCase();
    return q
      ? empItems.filter((i) => i.name.toLowerCase().includes(q) || i.code.toLowerCase().includes(q))
      : empItems;
  }, [empItems, empQ]);

  const filteredDrop = useMemo(() => {
    const q = dropQ.trim().toLowerCase();
    return q
      ? dropItems.filter(
          (i) => i.name.toLowerCase().includes(q) || i.code.toLowerCase().includes(q),
        )
      : dropItems;
  }, [dropItems, dropQ]);

  // --- Employment type CRUD ---
  const startEmpCreate = () => {
    setEmpEditingId(null);
    setEmpForm({ ...emptyEmp, sortOrder: empItems.length + 1 });
  };
  const startEmpEdit = (item: EmploymentTypeResponse) => {
    setEmpEditingId(item.id);
    setEmpForm({
      code: item.code,
      name: item.name,
      isActive: item.isActive,
      sortOrder: item.sortOrder,
    });
  };
  const submitEmp = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!empForm.code.trim() || !empForm.name.trim()) {
      toast({
        title: t("form.required"),
        description: t("empTypes.codeNameRequired"),
        variant: "destructive",
      });
      return;
    }
    setEmpSubmitting(true);
    try {
      const payload = {
        code: empForm.code.trim(),
        name: empForm.name.trim(),
        isActive: empForm.isActive,
        sortOrder: empForm.sortOrder || 0,
      };
      if (empEditingId == null) {
        await adminApi.createEmploymentType(payload);
        toast({ title: t("form.created") });
      } else {
        await adminApi.updateEmploymentType(empEditingId, payload);
        toast({ title: t("form.updated") });
      }
      setEmpEditingId(null);
      setEmpForm(emptyEmp);
      await loadEmp();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    } finally {
      setEmpSubmitting(false);
    }
  };
  const removeEmp = async (item: EmploymentTypeResponse) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteEmploymentType(item.id);
      setEmpItems((prev) => prev.filter((i) => i.id !== item.id));
      toast({ title: t("form.deleted") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    }
  };

  // --- Dropdown option CRUD ---
  const startDropCreate = () => {
    setDropEditingId(null);
    setDropForm({ ...emptyDrop, sortOrder: dropItems.length + 1 });
  };
  const startDropEdit = (item: RecruitmentDropdownOptionResponse) => {
    setDropEditingId(item.id);
    setDropForm({
      code: item.code,
      name: item.name,
      isActive: item.isActive,
      sortOrder: item.sortOrder,
    });
  };
  const submitDrop = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!dropForm.code.trim() || !dropForm.name.trim()) {
      toast({
        title: t("form.required"),
        description: t("empTypes.codeNameRequired"),
        variant: "destructive",
      });
      return;
    }
    setDropSubmitting(true);
    try {
      const payload = {
        type: dropType,
        code: dropForm.code.trim(),
        name: dropForm.name.trim(),
        isActive: dropForm.isActive,
        sortOrder: dropForm.sortOrder || 0,
      };
      if (dropEditingId == null) {
        await adminApi.createRecruitmentDropdownOption(payload);
        toast({ title: t("form.created") });
      } else {
        await adminApi.updateRecruitmentDropdownOption(dropEditingId, payload);
        toast({ title: t("form.updated") });
      }
      setDropEditingId(null);
      setDropForm(emptyDrop);
      await loadDrop(dropType);
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    } finally {
      setDropSubmitting(false);
    }
  };
  const removeDrop = async (item: RecruitmentDropdownOptionResponse) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    try {
      await adminApi.deleteRecruitmentDropdownOption(item.id);
      setDropItems((prev) => prev.filter((i) => i.id !== item.id));
      toast({ title: t("form.deleted") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    }
  };

  // --- Export ---
  const handleExport = () => {
    if (activeTab === "employment") {
      downloadCsv({
        filename: createCsvFilename("employment-types"),
        columns: [
          { header: "ID", value: "id" },
          { header: t("empTypes.code"), value: "code" },
          { header: t("empTypes.displayName"), value: "name" },
          {
            header: t("empTypes.active"),
            value: (r: EmploymentTypeResponse) => (r.isActive ? "Yes" : "No"),
          },
          { header: t("empTypes.sortOrder"), value: "sortOrder" },
        ],
        rows: filteredEmp,
      });
    } else {
      downloadCsv({
        filename: createCsvFilename(`recruitment-${dropType}`),
        columns: [
          { header: "ID", value: "id" },
          { header: t("empTypes.code"), value: "code" },
          { header: t("empTypes.displayName"), value: "name" },
          {
            header: t("empTypes.active"),
            value: (r: RecruitmentDropdownOptionResponse) => (r.isActive ? "Yes" : "No"),
          },
          { header: t("empTypes.sortOrder"), value: "sortOrder" },
        ],
        rows: filteredDrop,
      });
    }
  };

  const tabs: { key: Tab; label: string }[] = [
    { key: "employment", label: t("empTypes.employmentTypes") },
    { key: "experience", label: t("empTypes.experienceRequired") },
    { key: "benefit", label: t("empTypes.benefits") },
  ];

  const addLabel =
    activeTab === "employment"
      ? t("empTypes.addType")
      : activeTab === "experience"
        ? t("empTypes.addExpLevel")
        : t("empTypes.addBenefit");
  const isEmp = activeTab === "employment";
  const loading = isEmp ? empLoading : dropLoading;
  const filtered = isEmp ? filteredEmp : filteredDrop;
  const total = isEmp ? empItems.length : dropItems.length;
  const q = isEmp ? empQ : dropQ;
  const setQ = isEmp ? setEmpQ : setDropQ;

  // Bulk selection for employment types
  const empVisibleIds = useMemo(() => filteredEmp.map((i) => i.id), [filteredEmp]);
  const {
    selectedIds: empSelectedIds,
    bulkDeleting: empBulkDeleting,
    allVisibleSelected: empAllSelected,
    someVisibleSelected: empSomeSelected,
    toggleAllVisible: empToggleAll,
    toggleOne: empToggleOne,
    clearSelection: empClearSelection,
    handleBulkDelete: empBulkDelete,
  } = useBulkSelection<number>({
    visibleIds: empVisibleIds,
    deleteOne: (id) => adminApi.deleteEmploymentType(id),
    onAfter: async () => {
      await loadEmp();
    },
  });
  useEffect(() => {
    empClearSelection();
  }, [empQ, empClearSelection]);

  // Bulk selection for dropdown options
  const dropVisibleIds = useMemo(() => filteredDrop.map((i) => i.id), [filteredDrop]);
  const {
    selectedIds: dropSelectedIds,
    bulkDeleting: dropBulkDeleting,
    allVisibleSelected: dropAllSelected,
    someVisibleSelected: dropSomeSelected,
    toggleAllVisible: dropToggleAll,
    toggleOne: dropToggleOne,
    clearSelection: dropClearSelection,
    handleBulkDelete: dropBulkDelete,
  } = useBulkSelection<number>({
    visibleIds: dropVisibleIds,
    deleteOne: (id) => adminApi.deleteRecruitmentDropdownOption(id),
    onAfter: async () => {
      await loadDrop(dropType);
    },
  });
  useEffect(() => {
    dropClearSelection();
  }, [dropQ, activeTab, dropClearSelection]);

  const form = isEmp ? empForm : dropForm;
  const setForm = isEmp ? setEmpForm : setDropForm;
  const editingId = isEmp ? empEditingId : dropEditingId;
  const selectedIds = isEmp ? empSelectedIds : dropSelectedIds;
  const cancelEdit = () => {
    if (isEmp) {
      setEmpEditingId(null);
      setEmpForm(emptyEmp);
    } else {
      setDropEditingId(null);
      setDropForm(emptyDrop);
    }
  };

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("empTypes.title")}
          count={loading ? undefined : filtered.length}
          actions={
            <>
              {has("content.entity-translations.view") && (
                <Button asChild type="button" variant="outline" size="sm">
                  <Link
                    to={`/admin/translations?tab=entity&type=${
                      isEmp ? "EmploymentType" : "RecruitmentDropdownOption"
                    }`}
                  >
                    {t("translations.action.openContent")}
                  </Link>
                </Button>
              )}
              <AdminExportButton
                onClick={handleExport}
                disabled={loading || filtered.length === 0}
              />
              <Button
                type="button"
                variant="outline"
                onClick={isEmp ? startEmpCreate : startDropCreate}
              >
                <Plus className="mr-1.5 h-4 w-4" /> {addLabel}
              </Button>
            </>
          }
        />

        <PageTabs<Tab>
          label={t("empTypes.title")}
          value={activeTab}
          onChange={setActiveTab}
          tabs={tabs.map((tab) => ({ value: tab.key, label: tab.label }))}
        />

        <ListPanelFrame
          toolbar={
            <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
              <SearchIcon className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="emp-search"
                aria-label={t("common.search")}
                value={q}
                onChange={(e) => setQ(e.target.value)}
                placeholder={t("empTypes.searchPlaceholder")}
                className="h-9 pl-9"
              />
            </div>
          }
        >
          <form
            onSubmit={isEmp ? submitEmp : submitDrop}
            className="grid items-end gap-3 border-b border-border/80 bg-workspace/45 px-4 py-3.5 sm:grid-cols-2 lg:grid-cols-[1fr_1.5fr_7rem_auto_auto]"
          >
            <FieldScope className="space-y-1.5">
              <Label className="text-xs">{t("empTypes.code")}</Label>
              <Input
                value={form.code}
                onChange={(e) => setForm((p) => ({ ...p, code: e.target.value }))}
                placeholder={t("empTypes.codePlaceholder")}
                required
              />
            </FieldScope>
            <FieldScope className="space-y-1.5">
              <Label className="text-xs">{t("empTypes.displayName")}</Label>
              <Input
                value={form.name}
                onChange={(e) => setForm((p) => ({ ...p, name: e.target.value }))}
                placeholder={t("empTypes.namePlaceholder")}
                required
              />
            </FieldScope>
            <FieldScope className="space-y-1.5">
              <Label className="text-xs">{t("empTypes.sortOrder")}</Label>
              <Input
                type="number"
                value={form.sortOrder}
                onChange={(e) => setForm((p) => ({ ...p, sortOrder: Number(e.target.value) }))}
              />
            </FieldScope>
            <label className="flex h-9 items-center gap-2 text-sm font-medium">
              <Checkbox
                aria-label={t("empTypes.active")}
                checked={form.isActive}
                onCheckedChange={(v) => setForm((p) => ({ ...p, isActive: v === true }))}
              />
              {t("empTypes.active")}
            </label>
            <div className="flex items-center gap-2">
              <Button type="submit" disabled={isEmp ? empSubmitting : dropSubmitting}>
                {editingId == null ? t("form.create") : t("form.update")}
              </Button>
              {editingId != null && (
                <Button type="button" variant="outline" onClick={cancelEdit}>
                  {t("common.cancel")}
                </Button>
              )}
            </div>
          </form>
          <div className="p-3 empty:hidden">
            <BulkActionBar
              selectedCount={selectedIds.size}
              bulkDeleting={isEmp ? empBulkDeleting : dropBulkDeleting}
              onClear={isEmp ? empClearSelection : dropClearSelection}
              onBulkDelete={() => void (isEmp ? empBulkDelete : dropBulkDelete)()}
            />
          </div>
          {loading ? (
            <PageLoading />
          ) : filtered.length === 0 ? (
            <div className="p-3">
              <PageEmpty message={t("empTypes.noData")} />
            </div>
          ) : (
            <>
              <label className="flex items-center gap-3 border-b px-4 py-2 text-xs text-muted-foreground">
                <Checkbox
                  checked={
                    (isEmp ? empAllSelected : dropAllSelected)
                      ? true
                      : (isEmp ? empSomeSelected : dropSomeSelected)
                        ? "indeterminate"
                        : false
                  }
                  onCheckedChange={(v) => (isEmp ? empToggleAll : dropToggleAll)(v === true)}
                />
                {t("common.selectAll")}
              </label>
              <RegisterTable
                label={t("empTypes.title")}
                rows={filtered}
                emptyMessage={t("empTypes.noData")}
                columns={[
                  {
                    header: t("empTypes.displayName"),
                    cell: (item) => (
                      <div className="flex items-start gap-3">
                        <Checkbox
                          className="mt-0.5 shrink-0"
                          checked={selectedIds.has(item.id)}
                          onCheckedChange={(v) =>
                            (isEmp ? empToggleOne : dropToggleOne)(item.id, v === true)
                          }
                          aria-label={`${t("common.selectItem")} · ${item.name}`}
                        />
                        <div className="min-w-0">
                          <RecordName title={item.name} code={item.code} />
                        </div>
                      </div>
                    ),
                  },
                  {
                    header: t("empTypes.active"),
                    className: "w-32",
                    cell: (item) => (
                      <StatusPill tone={item.isActive ? "success" : "muted"}>
                        {t(item.isActive ? "common.on" : "common.off")}
                      </StatusPill>
                    ),
                  },
                  {
                    header: t("empTypes.sortOrder"),
                    className: "w-24",
                    cell: (item) => (
                      <span className="tabular-nums">{groupNumber(item.sortOrder)}</span>
                    ),
                  },
                  {
                    header: t("common.actions"),
                    className: "w-44 text-right",
                    cell: (item) => (
                      <div className="flex flex-wrap items-center gap-1 md:justify-end">
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => (isEmp ? startEmpEdit : startDropEdit)(item)}
                        >
                          <Pencil className="mr-1 h-3.5 w-3.5" /> {t("common.edit")}
                        </Button>
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => (isEmp ? removeEmp : removeDrop)(item)}
                          className="text-destructive hover:text-destructive"
                        >
                          <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("common.delete")}
                        </Button>
                      </div>
                    ),
                  },
                ]}
              />
            </>
          )}
        </ListPanelFrame>
      </div>
    </AdminLayout>
  );
};

export default EmploymentTypes;
