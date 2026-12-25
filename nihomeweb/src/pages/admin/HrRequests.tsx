import { useCallback, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Plus } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { lastPageForTotal } from "@/lib/pagination";
import {
  HR_REQUEST_STATUSES,
  HR_REQUEST_TYPES,
  hrRequestsApi,
  type HrRequestDetail,
  type HrRequestList,
} from "@/services/admin/hrRequestsApi";
import { HrRequestDetailDialog } from "./hr-requests/HrRequestDetailDialog";
import { HrRequestForm } from "./hr-requests/HrRequestForm";
import { HR_STATUS_TONE, hrSummary } from "./hr-requests/hrRequestText";

const PAGE_SIZE = 20;
const ALL = "all";

/** Internal HR requests (PH-14): leave, resignation and recruitment. */
const HrRequests = () => {
  const { t, lang } = useI18n();
  const [params, setParams] = useSearchParams();
  const openId = Number(params.get("id")) || null;
  const [list, setList] = useState<HrRequestList | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [type, setType] = useState(ALL);
  const [status, setStatus] = useState(ALL);
  const [page, setPage] = useState(1);
  const [form, setForm] = useState<{ returned: HrRequestDetail | null } | null>(null);

  const [revision, setRevision] = useState(0);
  const load = useCallback(() => setRevision((current) => current + 1), []);

  useEffect(() => {
    let ignore = false;
    setError(null);
    hrRequestsApi
      .list({
        type: type === ALL ? undefined : type,
        status: status === ALL ? undefined : status,
        skip: (page - 1) * PAGE_SIZE,
        take: PAGE_SIZE,
      })
      .then(({ data }) => {
        if (ignore) return;
        const lastPage = lastPageForTotal(data.total, PAGE_SIZE);
        if (page > lastPage) {
          setPage(lastPage);
          return;
        }
        setList(data);
      })
      .catch((err) => {
        if (!ignore) setError(extractApiError(err, t("hrRequests.loadError"), t));
      });
    return () => {
      ignore = true;
    };
  }, [type, status, page, revision, t]);

  const open = (id: number | null) =>
    setParams(
      (current) => {
        if (id) current.set("id", String(id));
        else current.delete("id");
        return current;
      },
      { replace: true },
    );

  const filter = (
    label: string,
    value: string,
    onChange: (value: string) => void,
    values: readonly string[],
    keyPrefix: string,
  ) => (
    <Select
      value={value}
      onValueChange={(next) => {
        onChange(next);
        setPage(1);
      }}
    >
      <SelectTrigger className="w-full sm:w-56" aria-label={t(label)}>
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value={ALL}>{t(`${label}.all`)}</SelectItem>
        {values.map((item) => (
          <SelectItem key={item} value={item}>
            {t(`${keyPrefix}.${item}`)}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  );

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("hrRequests.title")}
          count={list?.total}
          description={t("hrRequests.description")}
          actions={
            list?.creatableTypes.length ? (
              <Button onClick={() => setForm({ returned: null })}>
                <Plus className="mr-2 h-4 w-4" aria-hidden="true" />
                {t("hrRequests.create")}
              </Button>
            ) : undefined
          }
        />
        <div className="flex flex-col gap-2 sm:flex-row">
          {filter("hrRequests.filter.type", type, setType, HR_REQUEST_TYPES, "hrRequests.type")}
          {filter(
            "hrRequests.filter.status",
            status,
            setStatus,
            HR_REQUEST_STATUSES,
            "hrRequests.status",
          )}
        </div>
        {error && <PageError message={error} onRetry={load} />}
        {!error && !list && <PageLoading />}
        {!error && list && list.items.length === 0 && <PageEmpty message={t("hrRequests.empty")} />}
        {!error && list && list.items.length > 0 && (
          <ul className="divide-y rounded-lg border bg-card">
            {list.items.map((item) => (
              <li key={item.id}>
                <button
                  type="button"
                  onClick={() => open(item.id)}
                  className="flex w-full flex-col gap-1 px-4 py-3 text-left transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:flex-row sm:items-center sm:justify-between sm:gap-6"
                >
                  <span className="min-w-0">
                    <span className="block font-medium">
                      {t(`hrRequests.type.${item.type}`)} · {item.requesterName}
                    </span>
                    <span className="block break-words text-sm text-muted-foreground">
                      {item.code} · {hrSummary(item, lang, t)}
                    </span>
                  </span>
                  <span className="flex shrink-0 flex-wrap items-center gap-2 text-sm">
                    {item.currentApproverName && (
                      <span className="text-muted-foreground">
                        {t("hrRequests.waitingShort", { name: item.currentApproverName })}
                      </span>
                    )}
                    <Badge variant="outline" className={HR_STATUS_TONE[item.status]}>
                      {t(`hrRequests.status.${item.status}`)}
                    </Badge>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        )}
        {list && list.total > PAGE_SIZE && (
          <ListPagination
            page={page}
            pageSize={PAGE_SIZE}
            total={list.total}
            onPageChange={setPage}
          />
        )}
      </div>
      {openId && (
        <HrRequestDetailDialog
          id={openId}
          onClose={() => open(null)}
          onChanged={load}
          onResubmit={(returned) => {
            open(null);
            setForm({ returned });
          }}
        />
      )}
      {form && list && (
        <HrRequestForm
          types={list.creatableTypes}
          returned={form.returned}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            load();
            open(saved.id);
          }}
        />
      )}
    </AdminLayout>
  );
};

export default HrRequests;
