import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { getUiError } from "@/lib/apiError";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  BriefcaseBusiness,
  Building2,
  ExternalLink,
  FileSignature,
  FileText,
  Plus,
  ReceiptText,
  Search,
  Trash2,
  RefreshCw,
  Star,
  Upload,
  X,
  Pencil,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanel, ListTabs, PageHeader, statusTabs } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { ActivityTimeline } from "@/components/admin/ActivityTimeline";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError, isConcurrencyConflict } from "@/lib/apiError";
import { validateContact, type ContactIssue } from "@/lib/validation";
import { PageLoading, PageError, PageNoMatches, ListSkeleton } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { Textarea } from "@/components/ui/textarea";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { CUSTOMER_STATUS_STYLES } from "@/lib/crmStatusStyles";
import {
  adminApi,
  type CreateCustomerRequest,
  type CustomerActivityType,
  type CustomerContactResponse,
  type CustomerDocumentResponse,
  type CustomerDuplicateDetail,
  type DeletionImpactResponse,
  type CustomerListParams,
  type CustomerRelationshipStatus,
  type CustomerResponse,
  type CustomerType,
  type ContractResponse,
  type MasterDataOption,
  type OpportunityResponse,
  type OperationalProjectListItemResponse,
  type QuoteListItemResponse,
  type UpdateCustomerRequest,
  type UpsertCustomerContactRequest,
} from "@/services/adminApi";
import { formatDate, formatDateTime, formatMoney, todayIsoDate } from "@/lib/displaySettings";
import { formatTime } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const TYPES: CustomerType[] = ["Individual", "Company"];
/** Same limits as CustomerService: earliest representative birth year and care date. */
const EARLIEST_BIRTH_YEAR = 1900;
const EARLIEST_CARE_DATE = "2000-01-01";
/** This year in the display time zone, as the server checks it. */
const currentYear = () => Number(todayIsoDate().slice(0, 4));
const STATUSES: CustomerRelationshipStatus[] = ["Prospect", "InProgress", "Signed", "Suspended"];
const ACTIVITY_TYPES: CustomerActivityType[] = ["Call", "Email", "Meeting", "Note"];

const CUSTOMER_STATUS_DOT: Record<CustomerRelationshipStatus, string> = {
  Prospect: "bg-info",
  InProgress: "bg-info",
  Signed: "bg-success",
  Suspended: "bg-muted-foreground",
};

// Type badge is decorative — keeps Individual vs Company visually distinct without shouting.
const CUSTOMER_TYPE_STYLES: Record<CustomerType, string> = {
  Individual: "border-border bg-muted text-foreground",
  Company: "border-border bg-muted text-foreground",
};

const emptyContact: UpsertCustomerContactRequest = {
  fullName: "",
  position: "",
  phone: "",
  email: "",
  isPrimary: true,
  isLegalRepresentative: false,
};

/** NICON's business sector (from Danh mục) and what the customer does in it; both optional. */
function BusinessSectorFields({
  sectorCode,
  detail,
  sectors,
  onChange,
  t,
}: {
  sectorCode?: string | null;
  detail?: string | null;
  sectors: MasterDataOption[];
  onChange: (next: { businessSectorCode: string | null; businessDetail: string }) => void;
  t: (key: string) => string;
}) {
  const known = !sectorCode || sectors.some((s) => s.code === sectorCode);
  return (
    <>
      <FieldScope>
        <Label>{t("customers.field.businessSector")}</Label>
        <SearchableSelect
          value={sectorCode || "__none"}
          onChange={(v) =>
            onChange({
              businessSectorCode: v === "__none" ? null : v,
              businessDetail: detail ?? "",
            })
          }
          ariaLabel={t("customers.field.businessSector")}
          searchPlaceholder={t("customers.businessSector.search")}
          data-testid="customer-business-sector"
          options={[
            { value: "__none", label: t("customers.businessSector.none") },
            // A sector an admin switched off still shows on the customers that have it.
            ...(known ? [] : [{ value: sectorCode!, label: sectorCode! }]),
            ...sectors
              .filter((s) => s.isActive || s.code === sectorCode)
              .map((s) => ({ value: s.code, label: s.name })),
          ]}
        />
      </FieldScope>
      <FieldScope>
        <Label>{t("customers.field.businessDetail")}</Label>
        <Input
          value={detail ?? ""}
          maxLength={500}
          placeholder={t("customers.businessDetail.placeholder")}
          onChange={(e) =>
            onChange({ businessSectorCode: sectorCode ?? null, businessDetail: e.target.value })
          }
        />
      </FieldScope>
    </>
  );
}

const emptyCreate: CreateCustomerRequest = {
  type: "Individual",
  name: "",
  sourceCode: "",
  primaryContact: { ...emptyContact },
};

const formatFileSize = (bytes: number) => {
  if (bytes < 1024) return `${groupNumber(bytes)} B`;
  if (bytes < 1024 * 1024) return `${groupNumber((bytes / 1024).toFixed(1))} KB`;
  return `${groupNumber((bytes / (1024 * 1024)).toFixed(1))} MB`;
};

const AdminCustomers = () => {
  const uiError = useUiError();
  // The per-file limit from Settings, so the picker refuses what the server would.
  const customerUploadLimitMb = useUploadLimit("customers");
  const confirmAction = useConfirm();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canSeeAll = has(ADMIN_PERMS.customersViewAll);
  const canManage = has(ADMIN_PERMS.customersManage);
  const ownerOptions = useResponsibleOptions(canSeeAll);
  const canViewOpportunities = has(ADMIN_PERMS.opportunities);
  const canViewQuotes = has(ADMIN_PERMS.quotes);
  const canViewContracts = has(ADMIN_PERMS.contracts);
  const canViewOperationalProjects = has(ADMIN_PERMS.operationalProjects);

  const [rows, setRows] = useState<CustomerResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [sources, setSources] = useState<MasterDataOption[]>([]);
  const [sectors, setSectors] = useState<MasterDataOption[]>([]);

  const [typeFilter, setTypeFilter] = useState<CustomerType | "">("");
  const [statusFilter, setStatusFilter] = useState<CustomerRelationshipStatus | "">("");
  const [sourceFilter, setSourceFilter] = useState("");
  const [sectorFilter, setSectorFilter] = useState("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  // null until the first response: a count that is not known yet must not read as zero.
  const [tabCounts, setTabCounts] = useState<Record<string, number> | null>(null);
  const tabCount = tabCounts
    ? Object.values(tabCounts).reduce((sum, value) => sum + value, 0)
    : undefined;
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  const [creating, setCreating] = useState(false);
  const [saving, setSaving] = useState(false);
  const [createForm, setCreateForm] = useState<CreateCustomerRequest>(emptyCreate);
  const [createError, setCreateError] = useState<string | null>(null);
  const [duplicate, setDuplicate] = useState<CustomerDuplicateDetail | null>(null);
  const [overrideReason, setOverrideReason] = useState("");

  const [detail, setDetail] = useState<CustomerResponse | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [editing, setEditing] = useState(false);
  const [editForm, setEditForm] = useState<UpdateCustomerRequest | null>(null);
  const [savingEdit, setSavingEdit] = useState(false);

  const [contactForm, setContactForm] = useState<UpsertCustomerContactRequest | null>(null);
  const [savingContact, setSavingContact] = useState(false);

  const [activityType, setActivityType] = useState<CustomerActivityType>("Call");
  const [activityContent, setActivityContent] = useState("");
  const [activityFollowUp, setActivityFollowUp] = useState("");
  // When the call or visit happened. Empty means "now"; only an earlier day picked by the user
  // is sent, so a page left open past midnight never back-dates an entry.
  const [activityDate, setActivityDate] = useState("");
  const [addingActivity, setAddingActivity] = useState(false);

  const [documents, setDocuments] = useState<CustomerDocumentResponse[]>([]);
  const [documentsLoading, setDocumentsLoading] = useState(false);
  const [documentsError, setDocumentsError] = useState<string | null>(null);
  const [documentFiles, setDocumentFiles] = useState<File[]>([]);
  const [documentLabel, setDocumentLabel] = useState("");
  const [uploadingDocument, setUploadingDocument] = useState(false);
  const [deletingDocumentId, setDeletingDocumentId] = useState<number | null>(null);

  const [opportunities, setOpportunities] = useState<OpportunityResponse[]>([]);
  const [quotes, setQuotes] = useState<QuoteListItemResponse[]>([]);
  const [contracts, setContracts] = useState<ContractResponse[]>([]);
  const [operationalProjects, setOperationalProjects] = useState<
    OperationalProjectListItemResponse[]
  >([]);
  const [relatedTotals, setRelatedTotals] = useState({
    projects: 0,
    opportunities: 0,
    quotes: 0,
    contracts: 0,
  });
  const [relatedLoading, setRelatedLoading] = useState(false);
  const [relatedErrors, setRelatedErrors] = useState<
    Partial<Record<"projects" | "opportunities" | "quotes" | "contracts", string>>
  >({});
  const [deletingCustomer, setDeletingCustomer] = useState<CustomerResponse | null>(null);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteBusy, setDeleteBusy] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  useEffect(() => {
    const h = window.setTimeout(() => {
      setSearch(searchInput);
      setPage(1);
    }, 350);
    return () => window.clearTimeout(h);
  }, [searchInput]);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: CustomerListParams = {};
    if (typeFilter) params.type = typeFilter;
    if (statusFilter) params.status = statusFilter;
    if (sourceFilter) params.sourceCode = sourceFilter;
    if (sectorFilter) params.businessSectorCode = sectorFilter;
    if (search.trim()) params.search = search.trim();
    return params;
  }, [typeFilter, statusFilter, sourceFilter, sectorFilter, search]);

  const fetchList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listCustomers({ ...listFilters, page, pageSize });
      setRows(data.items);
      setTotal(data.total);
      setTabCounts(data.statusCounts ?? {});
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [page, listFilters, uiError]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const [source, sector] = await Promise.all([
          adminApi.getMasterDataOptions("customer_source", lang),
          // Switched-off sectors too, so customers that keep one still show its name.
          adminApi.getMasterDataOptions("business_sector", lang, true),
        ]);
        if (!cancelled) {
          setSources(source.data);
          setSectors(sector.data);
        }
      } catch {
        // best-effort — dropdown may just be empty
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [lang]);

  const sourceLabelByCode = useMemo(() => {
    const map = new Map<string, string>();
    sources.forEach((s) => map.set(s.code, s.name));
    return map;
  }, [sources]);
  const sectorLabel = useCallback(
    (code?: string | null) => (code ? (sectors.find((s) => s.code === code)?.name ?? code) : ""),
    [sectors],
  );

  const fetchDocuments = async (customerId: number) => {
    setDocumentsLoading(true);
    setDocumentsError(null);
    try {
      const { data } = await adminApi.listCustomerDocuments(customerId);
      setDocuments(data);
    } catch (err) {
      setDocumentsError(uiError(err));
    } finally {
      setDocumentsLoading(false);
    }
  };

  const fetchRelatedRecords = async (customerId: number) => {
    setRelatedLoading(true);
    setRelatedErrors({});

    await Promise.all([
      canViewOperationalProjects
        ? adminApi
            .listOperationalProjects({ customerId, pageSize: 100 })
            .then(({ data }) => {
              setOperationalProjects(data.items);
              setRelatedTotals((current) => ({ ...current, projects: data.total }));
            })
            .catch((error) =>
              setRelatedErrors((current) => ({ ...current, projects: uiError(error) })),
            )
        : Promise.resolve(),
      canViewOpportunities
        ? adminApi
            .listOpportunities({ customerId, pageSize: 100 })
            .then(({ data }) => {
              setOpportunities(data.items);
              setRelatedTotals((current) => ({ ...current, opportunities: data.total }));
            })
            .catch((error) =>
              setRelatedErrors((current) => ({
                ...current,
                opportunities: uiError(error),
              })),
            )
        : Promise.resolve(),
      canViewQuotes
        ? adminApi
            .listQuotes({ customerId, pageSize: 100 })
            .then(({ data }) => {
              setQuotes(data.items);
              setRelatedTotals((current) => ({ ...current, quotes: data.total }));
            })
            .catch((error) =>
              setRelatedErrors((current) => ({ ...current, quotes: uiError(error) })),
            )
        : Promise.resolve(),
      canViewContracts
        ? adminApi
            .listContracts({ customerId, pageSize: 100 })
            .then(({ data }) => {
              setContracts(data.items);
              setRelatedTotals((current) => ({ ...current, contracts: data.total }));
            })
            .catch((error) =>
              setRelatedErrors((current) => ({ ...current, contracts: uiError(error) })),
            )
        : Promise.resolve(),
    ]);

    setRelatedLoading(false);
  };

  // The lead conversion links point here with ?open={id}; this page read no
  // search params at all before, so those links only opened the list.
  const [searchParams] = useSearchParams();
  const [handledOpenId, setHandledOpenId] = useState<number | null>(null);

  const openDetail = async (id: number, options: { startEditing?: boolean } = {}) => {
    setDetailLoading(true);
    setDetail(null);
    setEditing(false);
    setEditForm(null);
    setDocuments([]);
    setOpportunities([]);
    setQuotes([]);
    setContracts([]);
    setOperationalProjects([]);
    setRelatedTotals({ projects: 0, opportunities: 0, quotes: 0, contracts: 0 });
    setRelatedErrors({});
    setDocumentFiles([]);
    setDocumentLabel("");
    try {
      const [{ data }] = await Promise.all([
        adminApi.getCustomer(id),
        fetchDocuments(id),
        fetchRelatedRecords(id),
      ]);
      setDetail(data);
      if (options.startEditing && canManage) {
        setEditForm({
          rowVersion: data.rowVersion,
          type: data.type,
          name: data.name,
          taxId: data.taxId,
          address: data.address,
          representativeName: data.representativeName,
          representativeBirthYear: data.representativeBirthYear ?? null,
          representativeAddress: data.representativeAddress ?? null,
          englishName: data.englishName ?? null,
          sourceCode: data.sourceCode,
          businessSectorCode: data.businessSectorCode ?? null,
          businessDetail: data.businessDetail ?? null,
          relationshipStatus: data.relationshipStatus,
          ownerUserId: data.ownerUserId,
          note: data.note,
        });
        setEditing(true);
      }
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setDetailLoading(false);
    }
  };

  useEffect(() => {
    const openId = Number(searchParams.get("open"));
    if (Number.isInteger(openId) && openId > 0 && handledOpenId !== openId) {
      setHandledOpenId(openId);
      void openDetail(openId);
    }
    // Same reason as Leads: openDetail here is a plain function, not a callback,
    // so deps hold only the values that actually drive the effect.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [handledOpenId, searchParams]);

  const closeDetail = () => {
    setDetail(null);
    setEditing(false);
    setEditForm(null);
    setContactForm(null);
    setActivityContent("");
    setActivityFollowUp("");
    setActivityDate("");
    setDocuments([]);
    setDocumentsError(null);
    setOpportunities([]);
    setQuotes([]);
    setContracts([]);
    setOperationalProjects([]);
    setRelatedTotals({ projects: 0, opportunities: 0, quotes: 0, contracts: 0 });
    setRelatedErrors({});
    setDocumentFiles([]);
    setDocumentLabel("");
  };

  const handleSaveCreate = async (opts?: { overrideReason?: string }) => {
    setCreateError(null);
    setDuplicate(null);

    const type = createForm.type;
    if (!createForm.name.trim() || !createForm.sourceCode) {
      setCreateError(t("customers.validation.missingFields"));
      return;
    }
    const createContactIssue = validateContact(
      createForm.primaryContact.phone,
      createForm.primaryContact.email,
    );
    if (createContactIssue) {
      setCreateError(contactIssueMessage(createContactIssue));
      return;
    }
    if (birthYearInvalid(createForm)) {
      setCreateError(t("customers.validation.representativeBirthYear"));
      return;
    }
    if (!createForm.ownerUserId) {
      setCreateError(t("people.ownerRequired"));
      return;
    }

    setSaving(true);
    try {
      // Strip empty strings so [EmailAddress] validation doesn't reject "".
      const primary = createForm.primaryContact;
      await adminApi.createCustomer({
        ...createForm,
        taxId: createForm.taxId?.trim() || undefined,
        address: createForm.address?.trim() || undefined,
        representativeName: createForm.representativeName?.trim() || undefined,
        ...companyOptional(createForm),
        note: createForm.note?.trim() || undefined,
        primaryContact: {
          // An individual is their own contact. A company's contact is the person
          // sales talks to, falling back to the representative, then the company name.
          fullName:
            (type === "Company"
              ? primary.fullName?.trim() || createForm.representativeName?.trim()
              : createForm.name.trim()) || createForm.name.trim(),
          position: primary.position?.trim() || undefined,
          phone: primary.phone?.trim() || undefined,
          email: primary.email?.trim() || undefined,
          isPrimary: true,
          // The server marks the legal representative from representativeName.
          isLegalRepresentative: false,
        },
        duplicateOverrideReason: opts?.overrideReason,
      });
      toast({ title: t("customers.created") });
      setCreating(false);
      setCreateForm(emptyCreate);
      setOverrideReason("");
      await fetchList();
    } catch (err) {
      const anyErr = err as { response?: { status?: number; data?: CustomerDuplicateDetail } };
      if (
        anyErr.response?.status === 409 &&
        anyErr.response.data &&
        "field" in anyErr.response.data
      ) {
        setDuplicate(anyErr.response.data);
      } else {
        setCreateError(uiError(err));
      }
    } finally {
      setSaving(false);
    }
  };

  const handleSaveEdit = async () => {
    if (!detail || !editForm) return;
    if (birthYearInvalid(editForm)) {
      toast({ title: t("customers.validation.representativeBirthYear"), variant: "destructive" });
      return;
    }
    setSavingEdit(true);
    try {
      const { data } = await adminApi.updateCustomer(detail.id, {
        ...editForm,
        taxId: editForm.taxId?.trim() || undefined,
        address: editForm.address?.trim() || undefined,
        representativeName: editForm.representativeName?.trim() || undefined,
        ...companyOptional(editForm),
        note: editForm.note?.trim() || undefined,
      });
      setDetail(data);
      setEditing(false);
      toast({ title: t("customers.updated") });
      // Patch the row in place. Refetching the whole list here swapped the table
      // for a loading state and rebuilt it, which is the flicker people noticed
      // when changing a customer's status. The save response already carries the
      // updated row, so nothing needs re-reading.
      setRows((prev) => prev.map((row) => (row.id === data.id ? data : row)));
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
      if (isConcurrencyConflict(err)) await openDetail(detail.id, { startEditing: true });
    } finally {
      setSavingEdit(false);
    }
  };

  const handleDelete = async (id: number) => {
    const customer = detail?.id === id ? detail : rows.find((row) => row.id === id);
    if (!customer) return;
    setDeletingCustomer(customer);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getCustomerDeletionImpact(id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };

  const confirmDelete = async (confirmation: string) => {
    if (!deletingCustomer || !deleteImpact) return null;
    setDeleteBusy(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteCustomer(deletingCustomer.id, {
        planToken: deleteImpact.planToken,
        confirmation,
        rowVersion: deletingCustomer.rowVersion,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setDeleteBusy(false);
    }
  };

  const completeDelete = async () => {
    const deletedId = deletingCustomer?.id;
    setDeletingCustomer(null);
    setDeleteImpact(null);
    toast({ title: t("customers.deleted") });
    if (detail?.id === deletedId) closeDetail();
    await fetchList();
  };

  const contactIssueMessage = (issue: Exclude<ContactIssue, null>) =>
    issue === "missing"
      ? t("validation.contact.missing")
      : issue === "phone"
        ? t("validation.phone.invalid")
        : t("validation.email.invalid");

  const handleSaveContact = async () => {
    if (!detail || !contactForm) return;
    if (!contactForm.fullName.trim()) {
      toast({ title: t("customers.validation.primaryContact"), variant: "destructive" });
      return;
    }
    const contactIssue = validateContact(contactForm.phone, contactForm.email);
    if (contactIssue) {
      toast({ title: contactIssueMessage(contactIssue), variant: "destructive" });
      return;
    }
    setSavingContact(true);
    try {
      await adminApi.upsertCustomerContact(detail.id, {
        id: contactForm.id,
        fullName: contactForm.fullName.trim(),
        position: contactForm.position?.trim() || undefined,
        phone: contactForm.phone?.trim() || undefined,
        email: contactForm.email?.trim() || undefined,
        isPrimary: contactForm.isPrimary,
        isLegalRepresentative: contactForm.isLegalRepresentative,
      });
      const { data } = await adminApi.getCustomer(detail.id);
      setDetail(data);
      setContactForm(null);
      toast({ title: t("customers.updated") });
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSavingContact(false);
    }
  };

  const handleDeleteContact = async (contact: CustomerContactResponse) => {
    if (!detail) return;
    if (detail.contacts.length <= 1) {
      toast({ title: t("customers.contact.lastOneCannotDelete"), variant: "destructive" });
      return;
    }
    if (detail.type === "Company" && contact.isLegalRepresentative) {
      toast({
        title: t("customers.contact.legalRepresentativeCannotDelete"),
        variant: "destructive",
      });
      return;
    }
    try {
      await adminApi.deleteCustomerContact(detail.id, contact.id);
      const { data } = await adminApi.getCustomer(detail.id);
      setDetail(data);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    }
  };

  const handleAddActivity = async () => {
    if (!detail || !activityContent.trim()) return;
    // A typed date can bypass the picker's max; a care date is never in the future.
    if (activityDate && (activityDate > todayIsoDate() || activityDate < EARLIEST_CARE_DATE)) {
      toast({ title: t("customers.validation.careDateRange"), variant: "destructive" });
      return;
    }
    setAddingActivity(true);
    try {
      await adminApi.addCustomerActivity(detail.id, {
        type: activityType,
        content: activityContent.trim(),
        // Today keeps the exact time; an earlier day is recorded as that date.
        occurredOn: activityDate && activityDate < todayIsoDate() ? activityDate : undefined,
        followUpDate: activityFollowUp || undefined,
      });
      const { data } = await adminApi.getCustomer(detail.id);
      setDetail(data);
      setActivityContent("");
      setActivityFollowUp("");
      setActivityDate("");
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setAddingActivity(false);
    }
  };

  const handleUploadDocument = async () => {
    if (!detail || documentFiles.length === 0) return;
    setUploadingDocument(true);
    const customerId = detail.id;
    const failed: string[] = [];
    let uploaded = 0;
    try {
      for (const file of documentFiles) {
        try {
          await adminApi.uploadCustomerDocument(customerId, file, documentLabel);
          uploaded += 1;
        } catch (err) {
          failed.push(`${file.name}: ${uiError(err)}`);
        }
      }
    } finally {
      setDocumentFiles([]);
      setUploadingDocument(false);
    }
    if (uploaded > 0) {
      setDocumentLabel("");
      await fetchDocuments(customerId);
      toast({ title: t("customers.document.uploaded") });
    }
    if (failed.length > 0) {
      toast({
        title: t("common.error"),
        description: failed.join(" · "),
        variant: "destructive",
      });
    }
  };

  const handleDeleteDocument = async (documentId: number) => {
    if (!detail || !(await confirmAction(t("customers.document.deleteConfirm")))) return;
    setDeletingDocumentId(documentId);
    try {
      await adminApi.deleteCustomerDocument(detail.id, documentId);
      setDocuments((current) => current.filter((document) => document.id !== documentId));
      toast({ title: t("customers.document.deleted") });
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setDeletingDocumentId(null);
    }
  };

  const primaryContact = (c: CustomerResponse) =>
    c.contacts.find((x) => x.isPrimary) ?? c.contacts[0];

  const { exporting, exportList } = useListExport();
  const exportCustomers = () =>
    exportList<CustomerResponse>({
      filename: "customers",
      loadPage: (nextPage) =>
        adminApi.listCustomers({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("customers.field.type"), value: (c) => t(`customers.type.${c.type}`) },
        { header: t("customers.field.name"), value: "name" },
        { header: t("customers.field.taxId"), value: (c) => c.taxId ?? "" },
        { header: t("customers.field.address"), value: (c) => c.address ?? "" },
        {
          header: t("customers.field.businessSector"),
          value: (c) => sectorLabel(c.businessSectorCode),
        },
        { header: t("customers.field.businessDetail"), value: (c) => c.businessDetail ?? "" },
        {
          header: t("customers.field.representativeName"),
          value: (c) => c.representativeName ?? "",
        },
        {
          header: t("customers.contact.fullName"),
          value: (c) => primaryContact(c)?.fullName ?? "",
        },
        { header: t("customers.contact.phone"), value: (c) => primaryContact(c)?.phone ?? "" },
        { header: t("customers.contact.email"), value: (c) => primaryContact(c)?.email ?? "" },
        {
          header: t("customers.field.source"),
          value: (c) => sourceLabelByCode.get(c.sourceCode) ?? c.sourceCode,
        },
        {
          header: t("customers.field.status"),
          value: (c) => t(`customers.status.${c.relationshipStatus}`),
        },
        { header: t("customers.field.owner"), value: (c) => c.ownerName ?? "" },
        { header: t("customers.field.createdAt"), value: (c) => formatDate(c.createdAt) },
      ],
    });

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("customers.title")}
          count={tabCount}
          description={
            canSeeAll || !tabCounts
              ? t("customers.subtitle")
              : t("customers.myScopeCount").replace("{count}", groupNumber(total))
          }
          actions={
            <>
              <Button variant="outline" onClick={() => void fetchList()}>
                <RefreshCw className="mr-1.5 h-4 w-4" /> {t("common.refresh")}
              </Button>
              <AdminExportButton
                onClick={() => void exportCustomers()}
                disabled={total === 0 || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && (
                <Button onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("customers.new")}
                </Button>
              )}
            </>
          }
        />

        <ListTabs
          label={t("customers.filter.status")}
          tabs={statusTabs(t("common.all"), STATUSES, tabCounts, statusFilter, (value) =>
            t(`customers.status.${value}`),
          )}
          value={statusFilter}
          onChange={(next) => {
            setStatusFilter(next);
            setPage(1);
          }}
        />
        <ListPanel
          search={
            <>
              <div className="sm:col-span-2 lg:col-span-1">
                <Label className="sr-only" htmlFor="customer-search">
                  {t("customers.filter.search")}
                </Label>
                <div className="relative">
                  <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                  <Input
                    id="customer-search"
                    value={searchInput}
                    onChange={(e) => setSearchInput(e.target.value)}
                    placeholder={t("customers.searchPlaceholder")}
                    className="pl-9"
                  />
                </div>
              </div>
            </>
          }
          filterCount={
            [typeFilter !== "", sourceFilter !== "", sectorFilter !== ""].filter(Boolean).length
          }
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={
            searchInput !== "" ||
            statusFilter !== "" ||
            [typeFilter !== "", sourceFilter !== "", sectorFilter !== ""].some(Boolean)
              ? () => {
                  setSearchInput("");
                  setSearch("");
                  setStatusFilter("");
                  setTypeFilter("");
                  setSourceFilter("");
                  setSectorFilter("");
                  setPage(1);
                }
              : undefined
          }
          filters={
            <>
              <FieldScope>
                <Label className="text-xs">{t("customers.filter.type")}</Label>
                <Select
                  value={typeFilter || "__all"}
                  onValueChange={(v) => {
                    setPage(1);
                    setTypeFilter(v === "__all" ? "" : (v as CustomerType));
                  }}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all">{t("customers.filter.all")}</SelectItem>
                    {TYPES.map((tp) => (
                      <SelectItem key={tp} value={tp}>
                        {t(`customers.type.${tp}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope>
                <Label className="text-xs">{t("customers.filter.source")}</Label>
                <Select
                  value={sourceFilter || "__all"}
                  onValueChange={(v) => {
                    setPage(1);
                    setSourceFilter(v === "__all" ? "" : v);
                  }}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__all">{t("customers.filter.all")}</SelectItem>
                    {sources.map((s) => (
                      <SelectItem key={s.code} value={s.code}>
                        {s.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope className="sm:col-span-2 lg:col-span-1">
                <Label className="text-xs">{t("customers.filter.businessSector")}</Label>
                <SearchableSelect
                  value={sectorFilter || "__all"}
                  onChange={(v) => {
                    setPage(1);
                    setSectorFilter(v === "__all" ? "" : v);
                  }}
                  ariaLabel={t("customers.filter.businessSector")}
                  searchPlaceholder={t("customers.businessSector.search")}

                  options={[
                    { value: "__all", label: t("customers.filter.all") },
                    // Only sectors still in use are offered as filters.
                    ...sectors
                      .filter((s) => s.isActive || s.code === sectorFilter)
                      .map((s) => ({ value: s.code, label: s.name })),
                  ]}
                />
              </FieldScope>
            </>
          }
        >
          {loading ? (
            <div className="p-3">
              <ListSkeleton />
            </div>
          ) : error ? (
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : rows.length === 0 && Object.keys(listFilters).length > 0 ? (
            <div className="p-3">
              <PageNoMatches
                onClear={() => {
                  setSearchInput("");
                  setSearch("");
                  setTypeFilter("");
                  setStatusFilter("");
                  setSourceFilter("");
                  setSectorFilter("");
                  setPage(1);
                }}
              />
            </div>
          ) : rows.length === 0 ? (
            <div className="flex flex-col items-center gap-3 p-10 text-center text-sm text-muted-foreground">
              <div className="rounded-full bg-muted p-3">
                <Search className="h-5 w-5" aria-hidden />
              </div>
              <p>{t("customers.empty")}</p>
              {canManage && (
                <Button size="sm" variant="outline" onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("customers.new")}
                </Button>
              )}
            </div>
          ) : (
            <div className="space-y-2">
              {/* Mobile / tablet card view — one <article> per customer. */}
              <div className="grid gap-2 p-3 xl:hidden">
                {rows.map((c) => {
                  const primary = primaryContact(c);
                  return (
                    <article
                      key={c.id}
                      className="cursor-pointer rounded-lg border bg-card p-3 transition-colors hover:bg-muted/40"
                      onClick={() => void openDetail(c.id)}
                    >
                      <header className="flex items-start gap-2">
                        <div className="min-w-0 flex-1">
                          <h3 className="break-words text-sm font-semibold leading-tight">
                            {c.name}
                          </h3>
                          {c.type === "Company" && c.taxId && (
                            <p className="mt-0.5 text-xs text-muted-foreground">MST: {c.taxId}</p>
                          )}
                        </div>
                        <Badge
                          variant="outline"
                          className={cn(
                            "shrink-0 whitespace-nowrap font-medium",
                            CUSTOMER_TYPE_STYLES[c.type],
                          )}
                        >
                          {t(`customers.type.${c.type}`)}
                        </Badge>
                      </header>

                      <div className="mt-2 flex flex-wrap items-center gap-1.5">
                        <Badge
                          variant="outline"
                          className={cn(
                            "gap-1.5 whitespace-nowrap font-medium",
                            CUSTOMER_STATUS_STYLES[c.relationshipStatus],
                          )}
                        >
                          <span
                            className={cn(
                              "h-1.5 w-1.5 rounded-full",
                              CUSTOMER_STATUS_DOT[c.relationshipStatus],
                            )}
                          />
                          {t(`customers.status.${c.relationshipStatus}`)}
                        </Badge>
                        <span className="text-xs text-muted-foreground">
                          {sourceLabelByCode.get(c.sourceCode) ?? c.sourceCode}
                        </span>
                      </div>

                      <dl className="mt-3 grid grid-cols-2 gap-x-3 gap-y-2 text-xs">
                        <div className="min-w-0">
                          <dt className="text-muted-foreground">
                            {t("customers.field.primaryContact")}
                          </dt>
                          <dd className="mt-0.5 min-w-0">
                            {primary ? (
                              <>
                                <div className="truncate font-medium">{primary.fullName}</div>
                                <div className="truncate text-muted-foreground">
                                  {primary.phone || primary.email || "—"}
                                </div>
                              </>
                            ) : (
                              <span className="text-muted-foreground">—</span>
                            )}
                          </dd>
                        </div>
                        {canSeeAll && (
                          <div className="min-w-0">
                            <dt className="text-muted-foreground">{t("customers.field.owner")}</dt>
                            <dd className="mt-0.5 truncate font-medium">{c.ownerName || "—"}</dd>
                          </div>
                        )}
                        <div className={cn("min-w-0", !canSeeAll && "col-start-2")}>
                          <dt className="text-muted-foreground">
                            {t("customers.field.createdAt")}
                          </dt>
                          <dd className="mt-0.5 font-medium">{formatDate(c.createdAt)}</dd>
                        </div>
                      </dl>

                      {canManage && (
                        <footer
                          className="mt-3 flex items-center justify-end gap-1 border-t pt-2"
                          onClick={(e) => e.stopPropagation()}
                        >
                          <Button
                            variant="ghost"
                            size="icon"
                            onClick={() => void openDetail(c.id, { startEditing: true })}
                            title={t("common.edit")}
                            aria-label={t("common.edit")}
                          >
                            <Pencil className="h-4 w-4" />
                          </Button>
                          <Button
                            variant="ghost"
                            size="icon"
                            className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                            onClick={() => void handleDelete(c.id)}
                            title={t("common.delete")}
                            aria-label={t("common.delete")}
                          >
                            <Trash2 className="h-4 w-4" />
                          </Button>
                        </footer>
                      )}
                    </article>
                  );
                })}
              </div>

              {/* Desktop table view (lg+). */}
              <div
                role="region"
                tabIndex={0}
                aria-label={t("nav.customers")}
                className="hidden overflow-x-auto xl:block"
              >
                <table className="w-full divide-y text-sm">
                  <thead className="border-b bg-slate-50/90 text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                    <tr>
                      <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                        {t("customers.field.type")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                        {t("customers.field.name")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                        {t("customers.field.primaryContact")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                        {t("customers.field.source")}
                      </th>
                      <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                        {t("customers.field.status")}
                      </th>
                      {canSeeAll && (
                        <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                          {t("customers.field.owner")}
                        </th>
                      )}
                      <th scope="col" className="whitespace-nowrap px-2.5 py-2.5 text-left">
                        {t("customers.field.createdAt")}
                      </th>
                      {canManage && (
                        <th scope="col" className="px-2 py-2.5">
                          <span className="sr-only">{t("common.actions")}</span>
                        </th>
                      )}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/80">
                    {rows.map((c) => {
                      const primary = primaryContact(c);
                      return (
                        <tr
                          key={c.id}
                          className="group cursor-pointer transition-colors hover:bg-workspace/50"
                          {...rowAction(() => void openDetail(c.id))}
                        >
                          <td className="whitespace-nowrap px-3 py-2.5">
                            <Badge
                              variant="outline"
                              className={cn(
                                "whitespace-nowrap font-medium",
                                CUSTOMER_TYPE_STYLES[c.type],
                              )}
                            >
                              {t(`customers.type.${c.type}`)}
                            </Badge>
                          </td>
                          <td className="max-w-[260px] px-2.5 py-2.5 text-[13px] font-medium text-foreground">
                            <div className="flex items-start gap-2">
                              <span
                                className={cn(
                                  "mt-0.5 inline-flex h-6 w-6 shrink-0 items-center justify-center rounded-md border font-mono text-[10.5px] font-semibold uppercase",
                                  c.type === "Company"
                                    ? "border-blue-500/20 bg-blue-500/8 text-blue-700"
                                    : "border-border/80 bg-slate-100 text-slate-600",
                                )}
                                aria-hidden
                              >
                                {c.name.trim().slice(0, 1)}
                              </span>
                              <div className="min-w-0">
                                <div className="truncate" title={c.name}>
                                  {c.name}
                                </div>
                                {c.type === "Company" && c.taxId && (
                                  <div className="mt-0.5 font-mono text-[11px] tabular-nums text-muted-foreground">
                                    MST: {c.taxId}
                                  </div>
                                )}
                              </div>
                            </div>
                          </td>
                          <td className="whitespace-nowrap px-2.5 py-2.5 font-mono text-xs tabular-nums">
                            {primary ? (
                              <>
                                {primary.phone && (
                                  <div className="text-foreground/90">{primary.phone}</div>
                                )}
                                {primary.email && (
                                  <div
                                    className="max-w-[180px] truncate text-[11px] text-muted-foreground"
                                    title={primary.email}
                                  >
                                    {primary.email}
                                  </div>
                                )}
                                {!primary.phone && !primary.email && "—"}
                              </>
                            ) : (
                              "—"
                            )}
                          </td>
                          <td className="whitespace-nowrap px-2.5 py-2.5 text-xs text-foreground/80">
                            {sourceLabelByCode.get(c.sourceCode) ?? c.sourceCode}
                          </td>
                          <td className="whitespace-nowrap px-2.5 py-2.5">
                            <Badge
                              variant="outline"
                              className={cn(
                                "gap-1.5 whitespace-nowrap font-medium",
                                CUSTOMER_STATUS_STYLES[c.relationshipStatus],
                              )}
                            >
                              <span
                                className={cn(
                                  "h-1.5 w-1.5 rounded-full",
                                  CUSTOMER_STATUS_DOT[c.relationshipStatus],
                                )}
                              />
                              {t(`customers.status.${c.relationshipStatus}`)}
                            </Badge>
                          </td>
                          {canSeeAll && (
                            <td className="max-w-[160px] whitespace-nowrap px-2.5 py-2.5 text-xs text-foreground/85">
                              <PersonChip name={c.ownerName} size="xs" />
                            </td>
                          )}
                          <td
                            className="whitespace-nowrap px-2.5 py-2.5 font-mono text-[11.5px] tabular-nums text-muted-foreground"
                            title={`${formatDate(c.createdAt)} ${formatTime(c.createdAt, lang, { hour: "2-digit", minute: "2-digit" })}`}
                          >
                            {formatDate(c.createdAt)}
                          </td>
                          {canManage && (
                            <td className="whitespace-nowrap px-2 py-2 text-right">
                              <div className="row-actions-reveal flex justify-end gap-0.5">
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  className="h-8 w-8 pointer-coarse:h-11 pointer-coarse:w-11 text-muted-foreground hover:text-foreground"
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    void openDetail(c.id, { startEditing: true });
                                  }}
                                  title={t("common.edit")}
                                  aria-label={t("common.edit")}
                                >
                                  <Pencil className="h-4 w-4" />
                                </Button>
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    void handleDelete(c.id);
                                  }}
                                  title={t("common.delete")}
                                  aria-label={t("common.delete")}
                                  className="h-8 w-8 pointer-coarse:h-11 pointer-coarse:w-11 text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                                >
                                  <Trash2 className="h-4 w-4" />
                                </Button>
                              </div>
                            </td>
                          )}
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {total > pageSize && (
            <div className="flex items-center justify-between border-t p-3 text-sm text-muted-foreground">
              <span>
                {groupNumber((page - 1) * pageSize + 1)}-
                {groupNumber(Math.min(page * pageSize, total))} / {groupNumber(total)}
              </span>
              <div className="flex gap-2">
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                  disabled={page === 1}
                >
                  ‹
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => setPage((p) => p + 1)}
                  disabled={page * pageSize >= total}
                >
                  ›
                </Button>
              </div>
            </div>
          )}
        </ListPanel>
      </div>

      {/* Create dialog */}
      <Dialog
        open={creating}
        onOpenChange={(o) => {
          if (!o) {
            setCreating(false);
            setCreateForm(emptyCreate);
            setCreateError(null);
          }
        }}
      >
        <DialogContent className="w-[95vw] max-w-2xl max-h-[90vh] overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("customers.new")}</DialogTitle>
            <DialogDescription>{t("customers.create.hint")}</DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <FieldScope>
                <Label>{t("customers.field.type")} *</Label>
                <Select
                  value={createForm.type}
                  onValueChange={(v) =>
                    setCreateForm((current) => ({ ...current, type: v as CustomerType }))
                  }
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {TYPES.map((tp) => (
                      <SelectItem key={tp} value={tp}>
                        {t(`customers.type.${tp}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope>
                <Label>{t("customers.field.source")} *</Label>
                <Select
                  value={createForm.sourceCode || undefined}
                  onValueChange={(v) => setCreateForm((current) => ({ ...current, sourceCode: v }))}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {sources.map((s) => (
                      <SelectItem key={s.code} value={s.code}>
                        {s.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            </div>
            <FieldScope>
              <Label>{t("customers.field.name")} *</Label>
              <Input
                value={createForm.name}
                onChange={(e) => setCreateForm((current) => ({ ...current, name: e.target.value }))}
                autoFocus
              />
            </FieldScope>
            <BusinessSectorFields
              sectorCode={createForm.businessSectorCode}
              detail={createForm.businessDetail}
              sectors={sectors}
              onChange={(next) => setCreateForm((current) => ({ ...current, ...next }))}
              t={t}
            />
            {createForm.type === "Company" && (
              <>
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <FieldScope>
                    <Label>{t("customers.field.taxId")}</Label>
                    <Input
                      value={createForm.taxId ?? ""}
                      onChange={(e) =>
                        setCreateForm((current) => ({ ...current, taxId: e.target.value }))
                      }
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("customers.field.representativeName")}</Label>
                    <Input
                      value={createForm.representativeName ?? ""}
                      onChange={(e) =>
                        setCreateForm((current) => ({
                          ...current,
                          representativeName: e.target.value,
                        }))
                      }
                    />
                  </FieldScope>
                </div>
                <FieldScope>
                  <Label>{t("customers.field.address")}</Label>
                  <Textarea
                    rows={2}
                    value={createForm.address ?? ""}
                    onChange={(e) =>
                      setCreateForm((current) => ({ ...current, address: e.target.value }))
                    }
                  />
                </FieldScope>
                <CompanyOptionalFields
                  idPrefix="create"
                  value={createForm}
                  onChange={(next) => setCreateForm((current) => ({ ...current, ...next }))}
                  t={t}
                />
                <p className="text-xs text-muted-foreground">
                  {t("customers.companyFields.later")}
                </p>
              </>
            )}
            <div className="rounded border p-3 space-y-3">
              <h4 className="text-sm font-medium">{t("customers.field.primaryContact")} *</h4>
              <p className="text-xs text-muted-foreground">
                {t(
                  createForm.type === "Company"
                    ? "customers.contact.companyContactHint"
                    : "customers.contact.nameDerived",
                )}
              </p>
              {createForm.type === "Company" && (
                <FieldScope>
                  <Label>{t("customers.contact.fullName")}</Label>
                  <Input
                    value={createForm.primaryContact.fullName ?? ""}
                    onChange={(e) =>
                      setCreateForm((current) => ({
                        ...current,
                        primaryContact: { ...current.primaryContact, fullName: e.target.value },
                      }))
                    }
                  />
                </FieldScope>
              )}
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <FieldScope>
                  <Label>{t("customers.contact.phone")}</Label>
                  <Input
                    value={createForm.primaryContact.phone ?? ""}
                    onChange={(e) =>
                      setCreateForm((current) => ({
                        ...current,
                        primaryContact: { ...current.primaryContact, phone: e.target.value },
                      }))
                    }
                  />
                </FieldScope>
                <FieldScope>
                  <Label>{t("customers.contact.email")}</Label>
                  <Input
                    type="email"
                    value={createForm.primaryContact.email ?? ""}
                    onChange={(e) =>
                      setCreateForm((current) => ({
                        ...current,
                        primaryContact: { ...current.primaryContact, email: e.target.value },
                      }))
                    }
                  />
                </FieldScope>
              </div>
            </div>
            <FieldScope>
              <Label>{t("customers.field.owner")} *</Label>
              <SearchableSelect
                value={createForm.ownerUserId ? String(createForm.ownerUserId) : ""}
                onChange={(v) =>
                  setCreateForm((current) => ({ ...current, ownerUserId: Number(v) }))
                }
                ariaLabel={t("customers.field.owner")}
                placeholder={t("people.select")}
                options={ownerOptions}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("customers.field.note")}</Label>
              <Textarea
                rows={2}
                value={createForm.note ?? ""}
                onChange={(e) => setCreateForm((current) => ({ ...current, note: e.target.value }))}
              />
            </FieldScope>
            {createError && (
              <p className="rounded bg-destructive/10 px-3 py-2 text-xs text-destructive">
                {createError}
              </p>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCreating(false)} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void handleSaveCreate()} disabled={saving}>
              {saving ? "…" : t("customers.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Duplicate override dialog */}
      <Dialog
        open={!!duplicate}
        onOpenChange={(o) => {
          if (!o) {
            setDuplicate(null);
            setOverrideReason("");
          }
        }}
      >
        <DialogContent className="w-[95vw] max-w-md sm:w-full">
          <DialogHeader>
            <DialogTitle>{t("customers.duplicate.title")}</DialogTitle>
            <DialogDescription>
              {duplicate
                ? t("customers.duplicate.body")
                    .replace("{name}", duplicate.existingCustomerName)
                    .replace("{id}", String(duplicate.existingCustomerId))
                    .replace("{field}", duplicate.field)
                    .replace("{value}", duplicate.value)
                : ""}
            </DialogDescription>
          </DialogHeader>
          <Textarea
            aria-label={t("a11yUi.reason")}
            value={overrideReason}
            onChange={(e) => setOverrideReason(e.target.value)}
            placeholder={t("customers.duplicate.reasonPlaceholder")}
            rows={3}
          />
          <DialogFooter>
            <Button
              variant="outline"
              onClick={() => {
                setDuplicate(null);
                setOverrideReason("");
              }}
              disabled={saving}
            >
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void handleSaveCreate({ overrideReason })}
              disabled={saving || !overrideReason.trim()}
            >
              {saving ? "…" : t("customers.duplicate.saveAnyway")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Detail dialog */}
      <Dialog open={!!detail || detailLoading} onOpenChange={(o) => !o && closeDetail()}>
        <DialogContent
          className="grid h-[90dvh] w-[95vw] max-w-3xl grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:h-[min(90dvh,44rem)] sm:w-full"
          data-testid="customer-detail-dialog"
        >
          {detailLoading ? (
            <>
              <DialogHeader>
                <DialogTitle className="sr-only">{t("customers.title")}</DialogTitle>
                <DialogDescription className="sr-only">{t("common.loading")}</DialogDescription>
              </DialogHeader>
              <PageLoading />
            </>
          ) : detail ? (
            <>
              <DialogHeader>
                <DialogTitle className="flex flex-wrap items-center gap-2">
                  {detail.name}
                  <Badge
                    variant="outline"
                    className={cn(
                      "whitespace-nowrap font-medium",
                      CUSTOMER_TYPE_STYLES[detail.type],
                    )}
                  >
                    {t(`customers.type.${detail.type}`)}
                  </Badge>
                  <Badge
                    variant="outline"
                    className={cn(
                      "gap-1.5 whitespace-nowrap font-medium",
                      CUSTOMER_STATUS_STYLES[detail.relationshipStatus],
                    )}
                  >
                    <span
                      className={cn(
                        "h-1.5 w-1.5 rounded-full",
                        CUSTOMER_STATUS_DOT[detail.relationshipStatus],
                      )}
                    />
                    {t(`customers.status.${detail.relationshipStatus}`)}
                  </Badge>
                </DialogTitle>
                <DialogDescription>
                  {sourceLabelByCode.get(detail.sourceCode) ?? detail.sourceCode} ·{" "}
                  {detail.ownerName ?? `#${detail.ownerUserId ?? "—"}`}
                </DialogDescription>
              </DialogHeader>

              <Tabs defaultValue="general" className="flex min-h-0 flex-col">
                <ScrollableTabsList
                  previousLabel={t("common.prev")}
                  nextLabel={t("common.next")}
                  className="shrink-0"
                  data-testid="customer-detail-tabs"
                >
                  <TabsTrigger className="h-12 shrink-0" value="general">
                    {t("customers.tab.general")}
                  </TabsTrigger>
                  <TabsTrigger className="h-12 shrink-0" value="contacts">
                    {t("customers.tab.contacts")} ({groupNumber(detail.contacts.length)})
                  </TabsTrigger>
                  <TabsTrigger className="h-12 shrink-0" value="related">
                    {t("customers.tab.related")}
                  </TabsTrigger>
                  <TabsTrigger className="h-12 shrink-0" value="documents">
                    {t("customers.tab.documents")} ({groupNumber(documents.length)})
                  </TabsTrigger>
                </ScrollableTabsList>

                <TabsContent
                  value="general"
                  className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  {!editing ? (
                    <>
                      <div className="grid grid-cols-1 gap-2.5 text-sm sm:grid-cols-2">
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.type")}
                          </div>
                          <div className="mt-0.5 font-medium text-foreground">
                            {t(`customers.type.${detail.type}`)}
                          </div>
                        </div>
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.status")}
                          </div>
                          <div className="mt-0.5 font-medium text-foreground">
                            {t(`customers.status.${detail.relationshipStatus}`)}
                          </div>
                        </div>
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.source")}
                          </div>
                          <div className="mt-0.5 font-medium text-foreground">
                            {sourceLabelByCode.get(detail.sourceCode) ?? detail.sourceCode}
                          </div>
                        </div>
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.owner")}
                          </div>
                          <div className="mt-0.5">
                            {detail.ownerName ? (
                              <PersonChip name={detail.ownerName} size="xs" />
                            ) : (
                              <span className="font-medium text-foreground">
                                {detail.ownerUserId ? `#${detail.ownerUserId}` : "—"}
                              </span>
                            )}
                          </div>
                        </div>
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2 sm:col-span-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.businessSector")}
                          </div>
                          <div className="mt-0.5 font-medium text-foreground">
                            {sectorLabel(detail.businessSectorCode) || "—"}
                            {detail.businessDetail ? ` · ${detail.businessDetail}` : ""}
                          </div>
                        </div>
                        {detail.type === "Company" && (
                          <>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.taxId")}
                              </div>
                              <div className="mt-0.5 font-mono text-[13px] font-medium text-foreground">
                                {detail.taxId || "—"}
                              </div>
                            </div>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.representativeName")}
                              </div>
                              <div className="mt-0.5 font-medium text-foreground">
                                {detail.representativeName || "—"}
                              </div>
                            </div>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2 sm:col-span-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.address")}
                              </div>
                              <div className="mt-0.5 whitespace-pre-wrap font-medium text-foreground">
                                {detail.address || "—"}
                              </div>
                            </div>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2 sm:col-span-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.englishName")}
                              </div>
                              <div className="mt-0.5 font-medium text-foreground">
                                {detail.englishName || "—"}
                              </div>
                            </div>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.representativeBirthYear")}
                              </div>
                              <div className="mt-0.5 font-mono tabular-nums font-medium text-foreground">
                                {detail.representativeBirthYear ?? "—"}
                              </div>
                            </div>
                            <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                              <div className="text-[11.5px] font-medium text-muted-foreground">
                                {t("customers.field.representativeAddress")}
                              </div>
                              <div className="mt-0.5 whitespace-pre-wrap font-medium text-foreground">
                                {detail.representativeAddress || "—"}
                              </div>
                            </div>
                          </>
                        )}
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.createdAt")}
                          </div>
                          <div className="mt-0.5 font-mono text-xs text-foreground">
                            {formatDateTime(detail.createdAt)}
                          </div>
                        </div>
                        <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2">
                          <div className="text-[11.5px] font-medium text-muted-foreground">
                            {t("customers.field.updatedAt")}
                          </div>
                          <div className="mt-0.5 font-mono text-xs text-foreground">
                            {formatDateTime(detail.updatedAt)}
                          </div>
                        </div>
                        {detail.note && (
                          <div className="rounded-lg border border-border/60 bg-muted/15 px-3 py-2 sm:col-span-2">
                            <div className="text-[11.5px] font-medium text-muted-foreground">
                              {t("customers.field.note")}
                            </div>
                            <div className="mt-0.5 whitespace-pre-wrap text-foreground">
                              {detail.note}
                            </div>
                          </div>
                        )}
                      </div>
                      {(() => {
                        const primary =
                          detail.contacts.find((c) => c.isPrimary) ?? detail.contacts[0];
                        if (!primary) return null;
                        return (
                          <div className="space-y-1 rounded-xl border border-blue-200/70 bg-blue-50/35 p-3.5 text-sm">
                            <div className="text-[11.5px] font-semibold text-blue-700">
                              {t("customers.field.primaryContact")}
                            </div>
                            <div className="font-semibold text-foreground">
                              {primary.fullName}
                              {primary.position && (
                                <span className="font-normal text-muted-foreground">
                                  {" "}
                                  · {primary.position}
                                </span>
                              )}
                            </div>
                            <div className="font-mono text-xs text-muted-foreground">
                              {primary.phone || "—"}
                              {primary.email && (
                                <span className="font-sans"> · {primary.email}</span>
                              )}
                            </div>
                          </div>
                        );
                      })()}

                      {/* Timeline / Care history section */}
                      <div className="rounded-md border p-3 space-y-3">
                        <div className="flex items-center justify-between">
                          <div className="text-xs font-medium text-muted-foreground">
                            {t("customers.tab.timeline")} ({groupNumber(detail.activities.length)})
                          </div>
                        </div>
                        {detail.activities.length === 0 ? (
                          <p className="rounded border border-dashed p-3 text-center text-xs text-muted-foreground">
                            {t("customers.activity.empty")}
                          </p>
                        ) : (
                          <ActivityTimeline
                            locale={lang}
                            todayLabel={t("common.today")}
                            className="max-h-48"
                            entries={detail.activities.map((a) => ({
                              id: a.id,
                              typeLabel: t(`customers.activity.${a.type}`),
                              content: a.content,
                              createdByName: a.createdByName,
                              // A date-only entry is its calendar date, whatever the display zone.
                              at: a.occurredOn ?? a.occurredAt,
                              dateOnly: !!a.occurredOn,
                              note: a.followUpDate
                                ? t("customers.activity.followUpOn", {
                                    date: formatDate(a.followUpDate),
                                  })
                                : null,
                            }))}
                          />
                        )}
                        {detail.relationshipStatus !== "Suspended" && canManage && (
                          <div className="flex flex-col gap-2 rounded border bg-muted/30 p-3">
                            <div className="flex flex-col gap-2 sm:flex-row">
                              <Select
                                value={activityType}
                                onValueChange={(v) => setActivityType(v as CustomerActivityType)}
                              >
                                <SelectTrigger
                                  aria-label={t("a11yUi.activityType")}
                                  className="w-full sm:w-[140px]"
                                >
                                  <SelectValue />
                                </SelectTrigger>
                                <SelectContent>
                                  {ACTIVITY_TYPES.map((tp) => (
                                    <SelectItem key={tp} value={tp}>
                                      {t(`customers.activity.${tp}`)}
                                    </SelectItem>
                                  ))}
                                </SelectContent>
                              </Select>
                              <Textarea
                                aria-label={t("a11yUi.activityContent")}
                                value={activityContent}
                                onChange={(e) => setActivityContent(e.target.value)}
                                placeholder={t("customers.activity.title")}
                                rows={2}
                                className="flex-1"
                              />
                            </div>
                            <div className="flex flex-col gap-1 sm:flex-row sm:items-center sm:gap-2">
                              <Label htmlFor="customer-activity-date" className="text-xs">
                                {t("customers.activity.occurredOn")}
                              </Label>
                              <Input
                                id="customer-activity-date"
                                type="date"
                                min={EARLIEST_CARE_DATE}
                                max={todayIsoDate()}
                                value={activityDate || todayIsoDate()}
                                // Picking today again means "now", like leaving the field alone.
                                onChange={(e) =>
                                  setActivityDate(
                                    e.target.value === todayIsoDate() ? "" : e.target.value,
                                  )
                                }
                                className="h-9 w-full sm:w-44"
                              />
                            </div>
                            <div className="flex flex-col gap-1 sm:flex-row sm:items-center sm:gap-2">
                              <Label htmlFor="customer-activity-follow-up" className="text-xs">
                                {t("customers.activity.followUpDate")}
                              </Label>
                              <Input
                                id="customer-activity-follow-up"
                                type="date"
                                min={todayIsoDate()}
                                value={activityFollowUp}
                                onChange={(e) => setActivityFollowUp(e.target.value)}
                                aria-describedby="customer-activity-follow-up-help"
                                className="h-9 w-full sm:w-44"
                              />
                              <span
                                id="customer-activity-follow-up-help"
                                className="text-xs text-muted-foreground"
                              >
                                {t("customers.activity.followUpHelp")}
                              </span>
                            </div>
                            <Button
                              size="sm"
                              onClick={() => void handleAddActivity()}
                              disabled={!activityContent.trim() || addingActivity}
                            >
                              {addingActivity ? "…" : t("customers.activity.add")}
                            </Button>
                          </div>
                        )}
                      </div>
                    </>
                  ) : (
                    editForm && (
                      <div className="space-y-3">
                        <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                          <FieldScope>
                            <Label>{t("customers.field.type")}</Label>
                            <Select
                              value={editForm.type}
                              onValueChange={(v) =>
                                setEditForm({ ...editForm, type: v as CustomerType })
                              }
                            >
                              <SelectTrigger>
                                <SelectValue />
                              </SelectTrigger>
                              <SelectContent>
                                {TYPES.map((tp) => (
                                  <SelectItem key={tp} value={tp}>
                                    {t(`customers.type.${tp}`)}
                                  </SelectItem>
                                ))}
                              </SelectContent>
                            </Select>
                          </FieldScope>
                          <FieldScope>
                            <Label>{t("customers.field.status")}</Label>
                            <Select
                              value={editForm.relationshipStatus}
                              onValueChange={(v) =>
                                setEditForm({
                                  ...editForm,
                                  relationshipStatus: v as CustomerRelationshipStatus,
                                })
                              }
                            >
                              <SelectTrigger>
                                <SelectValue />
                              </SelectTrigger>
                              <SelectContent>
                                {STATUSES.map((s) => (
                                  <SelectItem key={s} value={s}>
                                    {t(`customers.status.${s}`)}
                                  </SelectItem>
                                ))}
                              </SelectContent>
                            </Select>
                          </FieldScope>
                        </div>
                        <FieldScope>
                          <Label>{t("customers.field.name")}</Label>
                          <Input
                            value={editForm.name}
                            onChange={(e) => setEditForm({ ...editForm, name: e.target.value })}
                          />
                        </FieldScope>
                        {editForm.type === "Company" && (
                          <>
                            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                              <FieldScope>
                                <Label>{t("customers.field.taxId")}</Label>
                                <Input
                                  value={editForm.taxId ?? ""}
                                  onChange={(e) =>
                                    setEditForm({ ...editForm, taxId: e.target.value })
                                  }
                                />
                              </FieldScope>
                              <FieldScope>
                                <Label>{t("customers.field.representativeName")}</Label>
                                <Input
                                  value={editForm.representativeName ?? ""}
                                  onChange={(e) =>
                                    setEditForm({ ...editForm, representativeName: e.target.value })
                                  }
                                />
                              </FieldScope>
                            </div>
                            <FieldScope>
                              <Label>{t("customers.field.address")}</Label>
                              <Textarea
                                rows={2}
                                value={editForm.address ?? ""}
                                onChange={(e) =>
                                  setEditForm({ ...editForm, address: e.target.value })
                                }
                              />
                            </FieldScope>
                            <CompanyOptionalFields
                              idPrefix="edit"
                              value={editForm}
                              onChange={(next) => setEditForm({ ...editForm, ...next })}
                              t={t}
                            />
                          </>
                        )}
                        <FieldScope>
                          <Label>{t("customers.field.source")}</Label>
                          <Select
                            value={editForm.sourceCode}
                            onValueChange={(v) => setEditForm({ ...editForm, sourceCode: v })}
                          >
                            <SelectTrigger>
                              <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                              {sources.map((s) => (
                                <SelectItem key={s.code} value={s.code}>
                                  {s.name}
                                </SelectItem>
                              ))}
                            </SelectContent>
                          </Select>
                        </FieldScope>
                        <BusinessSectorFields
                          sectorCode={editForm.businessSectorCode}
                          detail={editForm.businessDetail}
                          sectors={sectors}
                          onChange={(next) => setEditForm({ ...editForm, ...next })}
                          t={t}
                        />
                        <FieldScope>
                          <Label>{t("customers.field.note")}</Label>
                          <Textarea
                            rows={2}
                            value={editForm.note ?? ""}
                            onChange={(e) => setEditForm({ ...editForm, note: e.target.value })}
                          />
                        </FieldScope>
                        <div className="flex gap-2">
                          <Button
                            size="sm"
                            onClick={() => void handleSaveEdit()}
                            disabled={savingEdit}
                          >
                            {savingEdit ? "…" : t("customers.save")}
                          </Button>
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => {
                              setEditing(false);
                              setEditForm(null);
                            }}
                          >
                            {t("common.cancel")}
                          </Button>
                        </div>
                      </div>
                    )
                  )}
                </TabsContent>

                <TabsContent
                  value="contacts"
                  className="min-h-0 flex-1 space-y-2 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  <ul className="space-y-2">
                    {detail.contacts.map((c) => (
                      <li
                        key={c.id}
                        className="flex items-start justify-between rounded border p-2 text-sm"
                      >
                        <div>
                          <div className="flex items-center gap-2 font-medium">
                            {c.fullName}
                            {c.isPrimary && (
                              <Badge variant="default" className="text-xs">
                                <Star className="mr-1 h-3 w-3" />
                                {t("customers.contact.primaryBadge")}
                              </Badge>
                            )}
                            {c.isLegalRepresentative && (
                              <Badge
                                variant="outline"
                                className="border-warning/40 bg-warning-soft text-xs text-warning-strong"
                              >
                                {t("customers.contact.legalRepresentativeBadge")}
                              </Badge>
                            )}
                          </div>
                          {c.position && (
                            <div className="text-xs text-muted-foreground">{c.position}</div>
                          )}
                          <div className="text-xs">
                            {c.phone || "—"} · {c.email || "—"}
                          </div>
                        </div>
                        {canManage && (
                          <div className="flex gap-1">
                            <Button
                              variant="ghost"
                              size="icon"
                              onClick={() => setContactForm({ ...c })}
                              title={t("customers.contact.edit")}
                              aria-label={t("customers.contact.edit")}
                            >
                              <Pencil className="h-4 w-4" />
                            </Button>
                            <Button
                              variant="ghost"
                              size="icon"
                              disabled={
                                detail.contacts.length <= 1 ||
                                (detail.type === "Company" && c.isLegalRepresentative)
                              }
                              onClick={() => void handleDeleteContact(c)}
                              title={t("common.delete")}
                              aria-label={t("common.delete")}
                              className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                            >
                              <Trash2 className="h-4 w-4" />
                            </Button>
                          </div>
                        )}
                      </li>
                    ))}
                  </ul>
                  {canManage && !contactForm && (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => setContactForm({ ...emptyContact, isPrimary: false })}
                    >
                      <Plus className="mr-1.5 h-4 w-4" /> {t("customers.contact.add")}
                    </Button>
                  )}
                  {contactForm && (
                    <div className="rounded border p-3 space-y-2">
                      <div className="flex items-center justify-between">
                        <h4 className="text-sm font-medium">
                          {contactForm.id
                            ? t("customers.contact.edit")
                            : t("customers.contact.add")}
                        </h4>
                        <Button
                          variant="ghost"
                          size="icon"
                          onClick={() => setContactForm(null)}
                          aria-label={t("common.close")}
                        >
                          <X className="h-4 w-4" />
                        </Button>
                      </div>
                      <div className="grid grid-cols-2 gap-2">
                        <FieldScope className="col-span-2">
                          <Label className="text-xs">{t("customers.contact.fullName")} *</Label>
                          <Input
                            value={contactForm.fullName}
                            onChange={(e) =>
                              setContactForm({ ...contactForm, fullName: e.target.value })
                            }
                          />
                        </FieldScope>
                        <FieldScope>
                          <Label className="text-xs">{t("customers.contact.phone")}</Label>
                          <Input
                            value={contactForm.phone ?? ""}
                            onChange={(e) =>
                              setContactForm({ ...contactForm, phone: e.target.value })
                            }
                          />
                        </FieldScope>
                        <FieldScope>
                          <Label className="text-xs">{t("customers.contact.email")}</Label>
                          <Input
                            type="email"
                            value={contactForm.email ?? ""}
                            onChange={(e) =>
                              setContactForm({ ...contactForm, email: e.target.value })
                            }
                          />
                        </FieldScope>
                      </div>
                      <label className="flex items-center gap-2 text-xs">
                        <Checkbox
                          checked={!!contactForm.isPrimary}
                          onCheckedChange={(v) =>
                            setContactForm({ ...contactForm, isPrimary: v === true })
                          }
                        />
                        {t("customers.contact.isPrimary")}
                      </label>
                      {detail.type === "Company" && (
                        <label className="flex items-center gap-2 text-xs">
                          <Checkbox
                            checked={!!contactForm.isLegalRepresentative}
                            onCheckedChange={(value) =>
                              setContactForm({
                                ...contactForm,
                                isLegalRepresentative: value === true,
                              })
                            }
                          />
                          {t("customers.contact.isLegalRepresentative")}
                        </label>
                      )}
                      <Button
                        size="sm"
                        onClick={() => void handleSaveContact()}
                        disabled={savingContact}
                      >
                        {savingContact ? "…" : t("customers.save")}
                      </Button>
                    </div>
                  )}
                </TabsContent>

                <TabsContent
                  value="related"
                  className="min-h-0 flex-1 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  {relatedLoading ? (
                    <div className="flex items-center justify-center gap-2 rounded-lg border border-dashed p-6 text-sm text-muted-foreground">
                      <RefreshCw className="h-4 w-4 animate-spin" aria-hidden />
                      {t("customers.tab.related.loading")}
                    </div>
                  ) : !canViewOperationalProjects &&
                    !canViewOpportunities &&
                    !canViewQuotes &&
                    !canViewContracts ? (
                    <p className="rounded-lg border border-dashed p-5 text-center text-sm text-muted-foreground">
                      {t("customers.tab.related.noAccess")}
                    </p>
                  ) : (
                    <div className="space-y-4">
                      {Object.keys(relatedErrors).length > 0 && (
                        <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
                          <span>{t("customers.tab.related.loadError")}</span>
                          <Button
                            variant="outline"
                            size="sm"
                            onClick={() => void fetchRelatedRecords(detail.id)}
                          >
                            <RefreshCw className="mr-1.5 h-3.5 w-3.5" /> {t("common.retry")}
                          </Button>
                        </div>
                      )}

                      {canViewOperationalProjects && (
                        <RelatedSection
                          title={t("customers.tab.related.projects")}
                          icon={<Building2 className="h-4 w-4 text-muted-foreground" />}
                          count={relatedTotals.projects}
                          emptyText={t("customers.tab.related.projects.empty")}
                          error={relatedErrors.projects}
                          viewAllHref={`/admin/operational-projects?customerId=${detail.id}`}
                          viewAllLabel={t("customers.tab.related.viewAll")}
                        >
                          {operationalProjects.map((project) => (
                            <RelatedRow
                              key={project.id}
                              title={`${project.code} · ${project.name}`}
                              subtitle={t(`operationalProjects.status.${project.status}`)}
                              value={t("operationalProjects.count.contractsWithValue", {
                                count: project.contractCount,
                              })}
                              href={`/admin/operational-projects/${project.id}`}
                            />
                          ))}
                        </RelatedSection>
                      )}

                      {canViewOpportunities && (
                        <RelatedSection
                          title={t("customers.tab.related.opportunities")}
                          icon={<BriefcaseBusiness className="h-4 w-4 text-info-strong" />}
                          count={relatedTotals.opportunities}
                          emptyText={t("customers.tab.related.opportunities.empty")}
                          error={relatedErrors.opportunities}
                          viewAllHref={`/admin/opportunities?customerId=${detail.id}`}
                          viewAllLabel={t("customers.tab.related.viewAll")}
                        >
                          {opportunities.map((opportunity) => (
                            <RelatedRow
                              key={opportunity.id}
                              title={opportunity.name}
                              subtitle={`${t(`opportunities.stage.${opportunity.stage}`)} · ${opportunity.winProbability}%`}
                              value={formatMoney(opportunity.estimatedValue, opportunity.currency)}
                              href={`/admin/opportunities?open=${opportunity.id}`}
                            />
                          ))}
                        </RelatedSection>
                      )}

                      {canViewQuotes && (
                        <RelatedSection
                          title={t("customers.tab.related.quotes")}
                          icon={<ReceiptText className="h-4 w-4 text-warning-strong" />}
                          count={relatedTotals.quotes}
                          emptyText={t("customers.tab.related.quotes.empty")}
                          error={relatedErrors.quotes}
                          viewAllHref={`/admin/quotes?customerId=${detail.id}`}
                          viewAllLabel={t("customers.tab.related.viewAll")}
                        >
                          {quotes.map((quote) => (
                            <RelatedRow
                              key={quote.id}
                              title={quote.code}
                              subtitle={`${t(`quotes.status.${quote.status}`)} · V${quote.version}`}
                              value={formatMoney(quote.grandTotal, quote.currency)}
                              href={`/admin/quotes/${quote.id}`}
                            />
                          ))}
                        </RelatedSection>
                      )}

                      {canViewContracts && (
                        <RelatedSection
                          title={t("customers.tab.related.contracts")}
                          icon={<FileSignature className="h-4 w-4 text-success-strong" />}
                          count={relatedTotals.contracts}
                          emptyText={t("customers.tab.related.contracts.empty")}
                          error={relatedErrors.contracts}
                          viewAllHref={`/admin/contracts?customerId=${detail.id}`}
                          viewAllLabel={t("customers.tab.related.viewAll")}
                        >
                          {contracts.map((contract) => (
                            <RelatedRow
                              key={contract.id}
                              title={contract.contractNumber}
                              subtitle={t(`contracts.status.${contract.status}`)}
                              value={formatMoney(contract.currentValue, contract.currency)}
                              href={`/admin/contracts/${contract.id}`}
                            />
                          ))}
                        </RelatedSection>
                      )}
                    </div>
                  )}
                </TabsContent>

                <TabsContent
                  value="documents"
                  className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  {canManage && (
                    <div className="grid gap-3 rounded-lg border bg-muted/20 p-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] sm:items-end">
                      <div className="space-y-1.5">
                        <Label htmlFor="customer-document-file">
                          {t("customers.document.file")}
                        </Label>
                        <MultiFilePicker
                          id="customer-document-file"
                          files={documentFiles}
                          onChange={setDocumentFiles}
                          accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                          maxSizeMb={customerUploadLimitMb}
                          hint={t("customers.document.fileTypes")}
                          testId="customer-document-file"
                        />
                      </div>
                      <div className="space-y-1.5">
                        <Label htmlFor="customer-document-label">
                          {t("customers.document.label")}
                        </Label>
                        <Input
                          id="customer-document-label"
                          value={documentLabel}
                          onChange={(event) => setDocumentLabel(event.target.value)}
                          maxLength={300}
                          placeholder={t("customers.document.labelPlaceholder")}
                        />
                      </div>
                      <Button
                        type="button"
                        onClick={() => void handleUploadDocument()}
                        disabled={documentFiles.length === 0 || uploadingDocument}
                      >
                        <Upload className="mr-1.5 h-4 w-4" />
                        {uploadingDocument
                          ? t("customers.document.uploading")
                          : t("customers.document.upload")}
                      </Button>
                    </div>
                  )}

                  {documentsLoading ? (
                    <div className="flex items-center justify-center gap-2 rounded border border-dashed p-6 text-sm text-muted-foreground">
                      <RefreshCw className="h-4 w-4 animate-spin" /> {t("common.loading")}
                    </div>
                  ) : documentsError ? (
                    <div className="flex flex-col items-center gap-2 rounded border border-destructive/40 p-4 text-center text-sm text-destructive">
                      <p>{documentsError}</p>
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => void fetchDocuments(detail.id)}
                      >
                        {t("common.retry")}
                      </Button>
                    </div>
                  ) : documents.length === 0 ? (
                    <div className="flex flex-col items-center gap-2 rounded border border-dashed p-6 text-center text-sm text-muted-foreground">
                      <FileText className="h-8 w-8" />
                      <p>{t("customers.document.empty")}</p>
                    </div>
                  ) : (
                    <ul className="grid gap-2 sm:grid-cols-2">
                      {documents.map((document) => (
                        <li
                          key={document.id}
                          className="flex min-w-0 items-start gap-3 rounded-lg border p-3"
                        >
                          <div className="rounded-md bg-muted p-2">
                            <FileText className="h-5 w-5 text-muted-foreground" />
                          </div>
                          <div className="min-w-0 flex-1">
                            <p
                              className="truncate text-sm font-medium"
                              title={document.originalFileName}
                            >
                              {document.label || document.originalFileName}
                            </p>
                            {document.label && (
                              <p
                                className="truncate text-xs text-muted-foreground"
                                title={document.originalFileName}
                              >
                                {document.originalFileName}
                              </p>
                            )}
                            <p className="text-xs text-muted-foreground">
                              {formatFileSize(document.fileSize)} ·{" "}
                              {formatDateTime(document.createdAt)}
                            </p>
                            {document.uploadedByName && (
                              <p className="truncate text-xs text-muted-foreground">
                                {t("customers.document.uploadedBy").replace(
                                  "{name}",
                                  document.uploadedByName,
                                )}
                              </p>
                            )}
                          </div>
                          <div className="flex shrink-0 gap-1">
                            <AdminFilePreview
                              url={document.filePath}
                              fileName={document.originalFileName}
                              contentType={document.contentType}
                              fetchFile={async () =>
                                (await adminApi.getCustomerDocumentContent(detail.id, document.id))
                                  .data
                              }
                            />
                            {canManage && (
                              <Button
                                type="button"
                                variant="ghost"
                                size="icon"
                                disabled={deletingDocumentId === document.id}
                                onClick={() => void handleDeleteDocument(document.id)}
                                title={t("common.delete")}
                                aria-label={t("common.delete")}
                                className="text-muted-foreground hover:bg-destructive/10 hover:text-destructive"
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            )}
                          </div>
                        </li>
                      ))}
                    </ul>
                  )}
                </TabsContent>
              </Tabs>

              <DialogFooter>
                <Button variant="outline" onClick={closeDetail}>
                  {t("common.close")}
                </Button>
              </DialogFooter>
            </>
          ) : null}
        </DialogContent>
      </Dialog>
      <DeletionImpactDialog
        open={deletingCustomer != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={deleteBusy}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !deleteBusy) {
            setDeletingCustomer(null);
            setDeleteImpact(null);
            setDeleteError(null);
          }
        }}
        onConfirm={confirmDelete}
        onCompleted={completeDelete}
      />
    </AdminLayout>
  );
};

export default AdminCustomers;

const RelatedSection = ({
  title,
  icon,
  count,
  emptyText,
  error,
  viewAllHref,
  viewAllLabel,
  children,
}: {
  title: string;
  icon: React.ReactNode;
  count: number;
  emptyText: string;
  error?: string;
  viewAllHref: string;
  viewAllLabel: string;
  children: React.ReactNode;
}) => (
  <section className="overflow-hidden rounded-lg border bg-card">
    <header className="flex items-center justify-between gap-3 border-b bg-muted/30 px-3 py-2.5">
      <div className="flex min-w-0 items-center gap-2 text-sm font-semibold">
        {icon}
        <span className="truncate">{title}</span>
        <Badge variant="secondary" className="h-5 min-w-5 justify-center px-1.5 text-xs">
          {groupNumber(count)}
        </Badge>
      </div>
      <Link to={viewAllHref} className="shrink-0 text-xs font-medium text-primary hover:underline">
        {viewAllLabel}
      </Link>
    </header>
    {error ? (
      <p className="p-4 text-center text-xs text-destructive">{error}</p>
    ) : count === 0 ? (
      <p className="p-4 text-center text-xs text-muted-foreground">{emptyText}</p>
    ) : (
      <ul className="divide-y">{children}</ul>
    )}
  </section>
);

const RelatedRow = ({
  title,
  subtitle,
  value,
  href,
}: {
  title: string;
  subtitle: string;
  value: string;
  href?: string;
}) => {
  const content = (
    <div className="flex items-start justify-between gap-3 px-3 py-2.5 text-sm hover:bg-muted/20">
      <div className="min-w-0">
        <div className="flex items-center gap-1 font-medium">
          <span className="truncate">{title}</span>
          {href && <ExternalLink className="h-3 w-3 shrink-0 text-muted-foreground" aria-hidden />}
        </div>
        <p className="mt-0.5 text-xs text-muted-foreground">{subtitle}</p>
      </div>
      <span className="shrink-0 text-right text-xs font-semibold sm:text-sm">{value}</span>
    </div>
  );

  return <li>{href ? <Link to={href}>{content}</Link> : content}</li>;
};

type CompanyOptionalValue = Pick<
  CreateCustomerRequest,
  "englishName" | "representativeBirthYear" | "representativeAddress"
>;

/**
 * Optional company details NICON asked for (feedback row 23): the English name and the legal
 * representative's birth year and address. All may be filled in later.
 */
function CompanyOptionalFields({
  idPrefix,
  value,
  onChange,
  t,
}: {
  idPrefix: string;
  value: CompanyOptionalValue;
  onChange: (next: CompanyOptionalValue) => void;
  t: (key: string, params?: Record<string, string | number>) => string;
}) {
  return (
    <>
      <FieldScope>
        <Label htmlFor={`${idPrefix}-english-name`}>{t("customers.field.englishName")}</Label>
        <Input
          id={`${idPrefix}-english-name`}
          value={value.englishName ?? ""}
          onChange={(e) => onChange({ englishName: e.target.value })}
        />
      </FieldScope>
      <div className="grid grid-cols-1 gap-3 sm:grid-cols-[10rem_1fr]">
        <FieldScope>
          <Label htmlFor={`${idPrefix}-rep-birth-year`}>
            {t("customers.field.representativeBirthYear")}
          </Label>
          <Input
            id={`${idPrefix}-rep-birth-year`}
            type="number"
            grouping={false}
            inputMode="numeric"
            min={EARLIEST_BIRTH_YEAR}
            max={currentYear()}
            value={value.representativeBirthYear ?? ""}
            onChange={(e) =>
              onChange({
                representativeBirthYear: e.target.value ? Number(e.target.value) : null,
              })
            }
          />
        </FieldScope>
        <FieldScope>
          <Label htmlFor={`${idPrefix}-rep-address`}>
            {t("customers.field.representativeAddress")}
          </Label>
          <Input
            id={`${idPrefix}-rep-address`}
            value={value.representativeAddress ?? ""}
            onChange={(e) => onChange({ representativeAddress: e.target.value })}
          />
        </FieldScope>
      </div>
    </>
  );
}

/** Company-only details, sent only for companies so a value typed before switching type is dropped. */
function companyOptional(
  form: CompanyOptionalValue & { type: CustomerType },
): CompanyOptionalValue {
  if (form.type !== "Company")
    return { englishName: null, representativeBirthYear: null, representativeAddress: null };
  return {
    englishName: form.englishName?.trim() || null,
    representativeBirthYear: form.representativeBirthYear ?? null,
    representativeAddress: form.representativeAddress?.trim() || null,
  };
}

/** A representative's birth year is a whole year from 1900 to this year. */
function birthYearInvalid(form: CompanyOptionalValue & { type: CustomerType }): boolean {
  const year = form.representativeBirthYear;
  if (form.type !== "Company" || year == null) return false;
  return !Number.isInteger(year) || year < EARLIEST_BIRTH_YEAR || year > currentYear();
}
