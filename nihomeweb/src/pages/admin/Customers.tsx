import { useUiError } from "@/hooks/useUiError";
import { randomId } from "@/lib/randomId";
import { STATUS_TONE_CLASSES, PLAIN_TAG } from "@/components/admin/StatusPill";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { getUiError } from "@/lib/apiError";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { Suspense, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { isAxiosError } from "axios";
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
import { lazyWithReload } from "@/lib/lazyWithReload";
import { ListPanel, ListTabs, PageHeader } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { ListPagination } from "@/components/admin/ListPagination";
import { ActivityTimeline } from "@/components/admin/ActivityTimeline";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
  RecordArchiveViews,
} from "@/components/admin/RecordArchive";
import { customerArchiveApi } from "@/services/admin/recordArchiveApi";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { cn } from "@/lib/utils";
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
  type CustomerGroup,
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
import { groupNumber } from "@/lib/numberFormat";

const TYPES: CustomerType[] = ["Individual", "Company"];
/** Same limits as CustomerService: earliest representative birth year and care date. */
const EARLIEST_BIRTH_YEAR = 1900;
const EARLIEST_CARE_DATE = "2000-01-01";
/** This year in the display time zone, as the server checks it. */
const currentYear = () => Number(todayIsoDate().slice(0, 4));
const STATUSES: CustomerRelationshipStatus[] = ["Prospect", "InProgress", "Signed", "Suspended"];
const ACTIVITY_TYPES: CustomerActivityType[] = ["Call", "Email", "Meeting", "Note"];

// Type badge is decorative — keeps Individual vs Company visually distinct without shouting.
const CUSTOMER_TYPE_STYLES: Record<CustomerType, string> = {
  Individual: PLAIN_TAG,
  Company: PLAIN_TAG,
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

const duplicateFromError = (err: unknown) => {
  if (!isAxiosError<CustomerDuplicateDetail>(err) || err.response?.status !== 409) return null;
  const match = err.response.data;
  return match?.field === "Phone" || match?.field === "TaxId" ? match : null;
};

const Opportunities = lazyWithReload(() => import("./Opportunities"));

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
  const canArchive = has(ADMIN_PERMS.customersArchive);
  const canRestore = has(ADMIN_PERMS.customersRestore);
  const canPurge = has(ADMIN_PERMS.customersPurge);
  const [archived, setArchived] = useState(false);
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
  const [groupFilter, setGroupFilter] = useState<CustomerGroup | "">("");
  const [sourceFilter, setSourceFilter] = useState("");
  const [sectorFilter, setSectorFilter] = useState("");
  const [searchInput, setSearchInput] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  // null until the first response: a count that is not known yet must not read as zero.
  const [tabCounts, setTabCounts] = useState<Record<CustomerGroup, number> | null>(null);
  const tabCount = tabCounts
    ? Object.values(tabCounts).reduce((sum, value) => sum + value, 0)
    : undefined;
  const [filtersOpen, setFiltersOpen] = useState(false);
  const pageSize = 20;

  const [creating, setCreating] = useState(false);
  const [saving, setSaving] = useState(false);
  const [createForm, setCreateForm] = useState<CreateCustomerRequest>(emptyCreate);
  const [createError, setCreateError] = useState<string | null>(null);
  const [duplicate, setDuplicate] = useState<{
    match: CustomerDuplicateDetail;
    retry: (reason: string) => Promise<void>;
    deletingContact?: boolean;
  } | null>(null);
  const [overrideReason, setOverrideReason] = useState("");

  const [detail, setDetail] = useState<CustomerResponse | null>(null);
  const canEditDetail = canManage && !detail?.archivedAt;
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
    if (groupFilter) params.group = groupFilter;
    if (sourceFilter) params.sourceCode = sourceFilter;
    if (sectorFilter) params.businessSectorCode = sectorFilter;
    if (search.trim()) params.search = search.trim();
    return params;
  }, [typeFilter, groupFilter, sourceFilter, sectorFilter, search]);

  const fetchList = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listCustomers({ ...listFilters, archived, page, pageSize });
      setRows(data.items);
      setTotal(data.total);
      setTabCounts(data.groupCounts ?? null);
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [archived, page, listFilters, uiError]);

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

  // A late reply for a customer that is no longer open must not replace the list.
  const openCustomerId = useRef(0);

  const fetchDocuments = async (customerId: number) => {
    if (openCustomerId.current !== customerId) return;
    setDocumentsLoading(true);
    setDocumentsError(null);
    try {
      const { data } = await adminApi.listCustomerDocuments(customerId);
      if (openCustomerId.current === customerId) setDocuments(data);
    } catch (err) {
      if (openCustomerId.current === customerId) setDocumentsError(uiError(err));
    } finally {
      if (openCustomerId.current === customerId) setDocumentsLoading(false);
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
    openCustomerId.current = id;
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
      if (options.startEditing && canManage && !data.archivedAt) {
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

  const duplicateMessage = (match: CustomerDuplicateDetail) =>
    t(
      match.existingCustomerArchived
        ? match.existingCustomerPurgeBlocking
          ? match.existingCustomerId == null
            ? "customers.duplicate.bodyPurgingHidden"
            : "customers.duplicate.bodyPurging"
          : match.existingCustomerId == null
            ? "customers.duplicate.bodyArchivedHidden"
            : "customers.duplicate.bodyArchived"
        : "customers.duplicate.body",
      {
        name: match.existingCustomerName ?? "",
        id: match.existingCustomerId ?? "",
        field: t(match.field === "TaxId" ? "customers.field.taxId" : "customers.contact.phone"),
        value: match.value,
      },
    );

  const handleSaveCreate = async (duplicateOverrideReason?: string) => {
    setCreateError(null);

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
        duplicateOverrideReason,
      });
      toast({ title: t("customers.created") });
      setCreating(false);
      setCreateForm(emptyCreate);
      await fetchList();
    } catch (err) {
      const match = duplicateFromError(err);
      if (match) {
        setDuplicate({ match, retry: handleSaveCreate });
      } else {
        setCreateError(uiError(err));
      }
    } finally {
      setSaving(false);
    }
  };

  const handleSaveEdit = async (duplicateOverrideReason?: string) => {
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
        duplicateOverrideReason,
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
      const match = duplicateFromError(err);
      if (match?.existingCustomerArchived) {
        setDuplicate({ match, retry: handleSaveEdit });
        return;
      }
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

  const archiveActions = (customer: CustomerResponse) => (
    <RecordArchiveActions
      record={customer}
      name={customer.name}
      api={customerArchiveApi}
      canArchive={canArchive}
      canRestore={canRestore}
      canPurge={canPurge}
      restoreWithoutDeadline
      showArchivedInfo={false}
      onChanged={(change) => {
        if (detail?.id === customer.id) {
          if (change === "purged") closeDetail();
          else void openDetail(customer.id);
        }
        void fetchList();
      }}
    />
  );

  const contactIssueMessage = (issue: Exclude<ContactIssue, null>) =>
    issue === "missing"
      ? t("validation.contact.missing")
      : issue === "phone"
        ? t("validation.phone.invalid")
        : t("validation.email.invalid");

  const handleSaveContact = async (duplicateOverrideReason?: string) => {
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
        duplicateOverrideReason,
      });
      const { data } = await adminApi.getCustomer(detail.id);
      setDetail(data);
      setContactForm(null);
      toast({ title: t("customers.updated") });
    } catch (err) {
      const match = duplicateFromError(err);
      if (match) {
        setDuplicate({ match, retry: handleSaveContact });
        return;
      }
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSavingContact(false);
    }
  };

  const handleDeleteContact = async (
    contact: CustomerContactResponse,
    duplicateOverrideReason?: string,
  ) => {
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
    setSavingContact(true);
    try {
      await adminApi.deleteCustomerContact(detail.id, contact.id, duplicateOverrideReason);
      const { data } = await adminApi.getCustomer(detail.id);
      setDetail(data);
    } catch (err) {
      const match = duplicateFromError(err);
      if (match) {
        setDuplicate({
          match,
          retry: (reason) => handleDeleteContact(contact, reason),
          deletingContact: true,
        });
        return;
      }
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSavingContact(false);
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

  // A retry of the same file and label sends the same key, so the server saves it once.
  const uploadKeys = useRef(new WeakMap<File, { label: string; key: string }>());
  const uploadKey = (file: File, label: string) => {
    const previous = uploadKeys.current.get(file);
    if (previous?.label === label) return previous.key;
    const key = randomId();
    uploadKeys.current.set(file, { label, key });
    return key;
  };

  const handleUploadDocument = async () => {
    if (!detail || documentFiles.length === 0) return;
    setUploadingDocument(true);
    const customerId = detail.id;
    const failed: string[] = [];
    const failedFiles: File[] = [];
    let uploaded = 0;
    try {
      for (const file of documentFiles) {
        try {
          const key = uploadKey(file, documentLabel);
          await adminApi.uploadCustomerDocument(customerId, file, documentLabel, key);
          uploaded += 1;
        } catch (err) {
          failedFiles.push(file);
          failed.push(`${file.name}: ${uiError(err)}`);
        }
      }
      // Also after a failure, and before the retry button unlocks: a file the server
      // saved before its reply was lost shows up here.
      await fetchDocuments(customerId);
    } finally {
      setDocumentFiles((current) => (current === documentFiles ? failedFiles : current));
      if (failedFiles.length === 0) setDocumentLabel("");
      setUploadingDocument(false);
    }
    if (uploaded > 0) toast({ title: t("customers.document.uploaded") });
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
  const groupLabels = {
    NoOpportunity: t("customers.group.noOpportunity"),
    Opportunity: t("customers.group.opportunity"),
    Quoted: t("customers.group.quoted"),
    Signed: t("customers.group.signed"),
    ProjectCompleted: t("customers.group.projectCompleted"),
  } satisfies Record<CustomerGroup, string>;
  const groupLabel = (customer: CustomerResponse) =>
    customer.group ? groupLabels[customer.group] : "";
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
          header: t("customers.group.label"),
          value: groupLabel,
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
    <>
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
              {!archived && (
                <AdminExportButton
                  onClick={() => void exportCustomers()}
                  disabled={total === 0 || exporting}
                  label={exporting ? t("common.exporting") : undefined}
                />
              )}
              {canManage && (
                <Button onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("customers.new")}
                </Button>
              )}
            </>
          }
        />

        <RecordArchiveViews
          archived={archived}
          onChange={(value) => {
            setArchived(value);
            setTabCounts(null);
            setPage(1);
          }}
        />
        <ListPanel
          views={
            <ListTabs
              label={t("customers.group.label")}
              tabs={[
                { value: "", label: t("common.all"), count: tabCount },
                ...(Object.keys(groupLabels) as CustomerGroup[]).map((group) => ({
                  value: group,
                  label: groupLabels[group],
                  count: tabCounts?.[group],
                })),
              ]}
              value={groupFilter}
              onChange={(next) => {
                setGroupFilter(next);
                setPage(1);
              }}
            />
          }
          footer={
            !error && (
              <ListPagination
                page={page}
                pageSize={pageSize}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            )
          }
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
            groupFilter !== "" ||
            [typeFilter !== "", sourceFilter !== "", sectorFilter !== ""].some(Boolean)
              ? () => {
                  setSearchInput("");
                  setSearch("");
                  setGroupFilter("");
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
                  setGroupFilter("");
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
              <p>{t(archived ? "recordArchive.empty" : "customers.empty")}</p>
              {canManage && !archived && (
                <Button size="sm" variant="outline" onClick={() => setCreating(true)}>
                  <Plus className="mr-1.5 h-4 w-4" /> {t("customers.new")}
                </Button>
              )}
            </div>
          ) : (
            <RegisterTable
              label={t("nav.customers")}
              rows={rows}
              emptyMessage={t("customers.empty")}
              onOpen={(c) => void openDetail(c.id)}
              columns={[
                {
                  header: t("customers.field.name"),
                  className: "w-1/3",
                  cell: (c) => (
                    <>
                      <RecordName
                        title={
                          <>
                            {c.name}
                            <ArchivedBadge record={c} />
                          </>
                        }
                        meta={[
                          t(`customers.type.${c.type}`),
                          c.type === "Company" && c.taxId ? `MST: ${c.taxId}` : null,
                          sourceLabelByCode.get(c.sourceCode) ?? c.sourceCode,
                          `${t("customers.field.createdAt")} ${formatDate(c.createdAt)}`,
                        ]}
                      />
                      <RecordArchiveInfo record={c} restoreWithoutDeadline />
                    </>
                  ),
                },
                {
                  header: t("customers.field.primaryContact"),
                  cell: (c) => {
                    const primary = primaryContact(c);
                    if (!primary) return "—";
                    return (
                      <>
                        <span className="block break-words">{primary.fullName}</span>
                        {[primary.phone, primary.email].filter(Boolean).map((value) => (
                          <span
                            key={value}
                            className="block text-xs text-muted-foreground [overflow-wrap:anywhere]"
                          >
                            {value}
                          </span>
                        ))}
                      </>
                    );
                  },
                },
                {
                  header: canSeeAll
                    ? `${t("customers.group.label")} / ${t("customers.field.owner")}`
                    : t("customers.group.label"),
                  cell: (c) => (
                    <span className="flex flex-col items-start gap-1">
                      <span>{groupLabel(c)}</span>
                      {c.relationshipStatus === "Suspended" && (
                        <Badge variant="outline" className={CUSTOMER_STATUS_STYLES.Suspended}>
                          {t("customers.status.Suspended")}
                        </Badge>
                      )}
                      {canSeeAll && <PersonChip name={c.ownerName} size="xs" />}
                    </span>
                  ),
                },
                ...(canManage || canArchive || canRestore || canPurge
                  ? [
                      {
                        header: t("common.actions"),
                        className: "text-right",
                        cell: (c: CustomerResponse) => (
                          <div
                            className="flex flex-wrap gap-1 md:justify-end"
                            onClick={(event) => event.stopPropagation()}
                          >
                            {canManage && !c.archivedAt && (
                              <Button
                                variant="ghost"
                                size="icon"
                                className="text-muted-foreground hover:text-foreground"
                                onClick={() => void openDetail(c.id, { startEditing: true })}
                                title={t("common.edit")}
                                aria-label={t("common.edit")}
                              >
                                <Pencil className="h-4 w-4" />
                              </Button>
                            )}
                            {archiveActions(c)}
                          </div>
                        ),
                      },
                    ]
                  : []),
              ]}
            />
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
              {duplicate ? duplicateMessage(duplicate.match) : ""}
            </DialogDescription>
          </DialogHeader>
          <Textarea
            aria-label={t("a11yUi.reason")}
            value={overrideReason}
            onChange={(e) => setOverrideReason(e.target.value)}
            placeholder={t("customers.duplicate.reasonPlaceholder")}
            maxLength={500}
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
              variant={duplicate?.deletingContact ? "destructive" : "default"}
              onClick={() => {
                setDuplicate(null);
                setOverrideReason("");
                void duplicate?.retry(overrideReason.trim());
              }}
              disabled={saving || !overrideReason.trim()}
            >
              {saving
                ? "…"
                : duplicate?.deletingContact
                  ? t("common.delete")
                  : t("customers.duplicate.saveAnyway")}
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
                  <ArchivedBadge record={detail} />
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
                    {t(`customers.status.${detail.relationshipStatus}`)}
                  </Badge>
                </DialogTitle>
                <DialogDescription className="flex flex-wrap items-center gap-x-4 gap-y-1">
                  <span>
                    {t("customers.field.source")}:{" "}
                    {sourceLabelByCode.get(detail.sourceCode) ?? detail.sourceCode}
                  </span>
                  <span className="inline-flex flex-wrap items-center gap-1.5">
                    {t("customers.field.owner")}:
                    {detail.ownerName ? <PersonChip name={detail.ownerName} size="xs" /> : "—"}
                  </span>
                </DialogDescription>
                {/* Kept in the header: the dialog grid has one row each for header, tabs and footer. */}
                <div className="flex flex-wrap items-start gap-2 pt-1.5 text-left empty:hidden">
                  <RecordArchiveInfo record={detail} restoreWithoutDeadline />
                  {archiveActions(detail)}
                </div>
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
                  {canViewOpportunities && (
                    <TabsTrigger className="h-12 shrink-0" value="opportunities">
                      {t("nav.opportunities")}
                    </TabsTrigger>
                  )}
                  <TabsTrigger className="h-12 shrink-0" value="documents">
                    {t("customers.tab.documents")} ({groupNumber(documents.length)})
                  </TabsTrigger>
                </ScrollableTabsList>

                <TabsContent
                  value="general"
                  className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  {!editing ? (
                    // One sheet with ruled sections: who to call, the facts, then the care history.
                    // The dialog heading already shows the type, status, source and owner.
                    <div className="divide-y divide-border/80 rounded-xl border border-border">
                      {(() => {
                        const primary =
                          detail.contacts.find((c) => c.isPrimary) ?? detail.contacts[0];
                        if (!primary) return null;
                        return (
                          <div className="space-y-1 p-4 text-sm sm:p-5">
                            <div className="text-sm font-semibold text-foreground">
                              {t("customers.field.primaryContact")}
                            </div>
                            <div className="font-medium text-foreground">
                              {primary.fullName}
                              {primary.position && (
                                <span className="font-normal text-muted-foreground">
                                  {" "}
                                  · {primary.position}
                                </span>
                              )}
                            </div>
                            <div className="break-words font-mono text-xs text-muted-foreground">
                              {primary.phone || "—"}
                              {primary.email && (
                                <span className="font-sans"> · {primary.email}</span>
                              )}
                            </div>
                          </div>
                        );
                      })()}

                      <dl className="grid grid-cols-1 gap-x-6 gap-y-4 p-4 sm:grid-cols-2 sm:p-5">
                        <div className="min-w-0 sm:col-span-2">
                          <dt className="text-xs text-muted-foreground">
                            {t("customers.field.businessSector")}
                          </dt>
                          <dd className="mt-1 break-words text-sm font-medium text-foreground">
                            {sectorLabel(detail.businessSectorCode) || "—"}
                            {detail.businessDetail ? ` · ${detail.businessDetail}` : ""}
                          </dd>
                        </div>
                        {detail.type === "Company" && (
                          <>
                            <div className="min-w-0">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.taxId")}
                              </dt>
                              <dd className="mt-1 break-words font-mono text-sm font-medium text-foreground">
                                {detail.taxId || "—"}
                              </dd>
                            </div>
                            <div className="min-w-0">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.representativeName")}
                              </dt>
                              <dd className="mt-1 break-words text-sm font-medium text-foreground">
                                {detail.representativeName || "—"}
                              </dd>
                            </div>
                            <div className="min-w-0 sm:col-span-2">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.address")}
                              </dt>
                              <dd className="mt-1 break-words whitespace-pre-wrap text-sm font-medium text-foreground">
                                {detail.address || "—"}
                              </dd>
                            </div>
                            <div className="min-w-0 sm:col-span-2">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.englishName")}
                              </dt>
                              <dd className="mt-1 break-words text-sm font-medium text-foreground">
                                {detail.englishName || "—"}
                              </dd>
                            </div>
                            <div className="min-w-0">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.representativeBirthYear")}
                              </dt>
                              <dd className="mt-1 break-words font-mono text-sm font-medium tabular-nums text-foreground">
                                {detail.representativeBirthYear ?? "—"}
                              </dd>
                            </div>
                            <div className="min-w-0">
                              <dt className="text-xs text-muted-foreground">
                                {t("customers.field.representativeAddress")}
                              </dt>
                              <dd className="mt-1 break-words whitespace-pre-wrap text-sm font-medium text-foreground">
                                {detail.representativeAddress || "—"}
                              </dd>
                            </div>
                          </>
                        )}
                        <div className="min-w-0">
                          <dt className="text-xs text-muted-foreground">
                            {t("customers.field.createdAt")}
                          </dt>
                          <dd className="mt-1 break-words font-mono text-xs text-foreground">
                            {formatDateTime(detail.createdAt)}
                          </dd>
                        </div>
                        <div className="min-w-0">
                          <dt className="text-xs text-muted-foreground">
                            {t("customers.field.updatedAt")}
                          </dt>
                          <dd className="mt-1 break-words font-mono text-xs text-foreground">
                            {formatDateTime(detail.updatedAt)}
                          </dd>
                        </div>
                        {detail.note && (
                          <div className="min-w-0 sm:col-span-2">
                            <dt className="text-xs text-muted-foreground">
                              {t("customers.field.note")}
                            </dt>
                            <dd className="mt-1 break-words whitespace-pre-wrap text-sm text-foreground">
                              {detail.note}
                            </dd>
                          </div>
                        )}
                      </dl>

                      {/* Timeline / Care history section */}
                      <div className="space-y-3 p-4 sm:p-5">
                        <div className="flex items-center justify-between">
                          <div className="text-sm font-semibold text-foreground">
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
                        {detail.relationshipStatus !== "Suspended" && canEditDetail && (
                          <div className="flex flex-col gap-2 border-t border-border/80 pt-3">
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
                    </div>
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
                              <Badge variant="outline">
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
                        {canEditDetail && (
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
                                savingContact ||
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
                  {canEditDetail && !contactForm && (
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

                {canViewOpportunities && (
                  <TabsContent value="opportunities" className="mt-4 min-w-0">
                    <Suspense fallback={<PageLoading />}>
                      <Opportunities key={detail.id} embedded customer={detail} />
                    </Suspense>
                  </TabsContent>
                )}
                <TabsContent
                  value="documents"
                  className="min-h-0 flex-1 space-y-3 overflow-y-auto overscroll-contain pr-1 pt-3"
                >
                  {canEditDetail && (
                    <div className="grid gap-3 rounded-lg border bg-muted/20 p-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] sm:items-end">
                      <div className="space-y-1.5">
                        <Label htmlFor="customer-document-file">
                          {t("customers.document.file")}
                        </Label>
                        <MultiFilePicker
                          id="customer-document-file"
                          files={documentFiles}
                          onChange={setDocumentFiles}
                          disabled={uploadingDocument}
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
                          disabled={uploadingDocument}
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
                            {canEditDetail && (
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
    </>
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
