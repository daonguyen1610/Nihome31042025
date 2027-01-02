import { useDeferredValue, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Download } from "lucide-react";
import { Link } from "react-router-dom";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { ListPanelFrame } from "@/components/admin/ListLayout";
import {
  InlineWarning,
  PageEmpty,
  PageError,
  PageLoading,
  PageNoMatches,
} from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { formatNumber, numberFormatter } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";
import { adminApi, type CostPlanLine, type CostPlanReport } from "@/services/adminApi";
import { vnd } from "../finance/cashFlowFormat";

const number = numberFormatter();

export function CostPlanPanel({
  projectId,
  quantitiesOnly = false,
}: {
  projectId: number;
  quantitiesOnly?: boolean;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { data, error, refetch } = useQuery({
    queryKey: ["cost-plan", projectId],
    queryFn: async ({ signal }) => (await adminApi.getCostPlan(projectId, signal)).data,
    retry: false,
    gcTime: 0,
  });

  if (error) return <PageError message={uiError(error)} onRetry={() => void refetch()} />;
  if (!data) return <PageLoading />;
  if (data.state !== "Ready") return <PageEmpty message={t(`costPlan.state.${data.state}`)} />;
  return (
    <ReadyPlan key={projectId} projectId={projectId} plan={data} quantitiesOnly={quantitiesOnly} />
  );
}

function ReadyPlan({
  projectId,
  plan,
  quantitiesOnly,
}: {
  projectId: number;
  plan: CostPlanReport;
  quantitiesOnly: boolean;
}) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const [exporting, setExporting] = useState(false);
  const [downloadError, setDownloadError] = useState("");
  const projected = plan.projectedAmount != null;
  const totals = [
    { label: t("costPlan.column.original"), value: vnd(plan.originalAmount) },
    { label: t("costPlan.column.current"), value: vnd(plan.currentAmount) },
    { label: t("costPlan.totalUnconfirmed"), value: vnd(plan.unconfirmedAmount) },
  ];
  if (projected)
    totals.push({ label: t("costPlan.column.projected"), value: vnd(plan.projectedAmount) });

  async function download() {
    setExporting(true);
    setDownloadError("");
    try {
      const { data } = await adminApi.exportCostPlan(projectId, lang);
      saveBlob(data, `cost-plan-${plan.projectCode}.xlsx`);
    } catch (error) {
      setDownloadError(await extractDownloadError(error, t("common.error"), t));
    } finally {
      setExporting(false);
    }
  }

  return (
    <section className="min-w-0 space-y-4">
      {quantitiesOnly ? (
        <PlanLines lines={plan.lines} projected={false} quantitiesOnly />
      ) : (
        <>
          {plan.staleMrBoq && (
            <InlineWarning
              message={t("costPlan.stale")}
              action={
                has(ADMIN_PERMS.variationOrders) && (
                  <Button asChild variant="outline" size="sm">
                    <Link to={`/admin/construction/variation-orders?projectId=${projectId}`}>
                      {t("procurement.boq.forecast.openVo")}
                    </Link>
                  </Button>
                )
              }
            />
          )}
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div className="min-w-0 text-sm text-muted-foreground">
              <p>
                {t("costPlan.basis")} {t("costPlan.rate", { rate: formatNumber(plan.usdVndRate) })}
              </p>
              {!projected && <p>{t("costPlan.hidden")}</p>}
            </div>
            <Button variant="outline" onClick={download} disabled={exporting}>
              <Download aria-hidden />
              {t("costPlan.export")}
            </Button>
          </div>
          {downloadError && <InlineWarning message={downloadError} />}
          <KeyFigureStrip items={totals} />
          {plan.lines.length ? (
            <PlanLines lines={plan.lines} projected={projected} />
          ) : (
            <PageEmpty message={t("costPlan.empty")} />
          )}
          {plan.unallocated.length > 0 && (
            <div className="space-y-2">
              <h3 className="text-sm font-semibold">{t("costPlan.unallocated")}</h3>
              <p className="text-sm text-muted-foreground">
                {t("projectProfit.cost.unallocatedHelp")}
              </p>
              <ul className="divide-y rounded-xl border bg-card text-sm">
                {plan.unallocated.map((item, index) => (
                  <li
                    key={item.contractId ?? index}
                    className="flex flex-wrap justify-between gap-2 p-3"
                  >
                    <div className="min-w-0 break-words">
                      {[item.contractNumber, item.counterparty].filter(Boolean).join(" · ")}
                      <p className="text-muted-foreground">
                        {t(
                          item.hasLines
                            ? "costPlan.appendices"
                            : "projectProfit.cost.contractWithoutLines",
                        )}
                      </p>
                    </div>
                    {item.amount != null && (
                      <span className="font-mono tabular-nums">{vnd(item.amount)}</span>
                    )}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </>
      )}
    </section>
  );
}

const columns = [
  "code",
  "description",
  "unitPrice",
  "original",
  "current",
  "unconfirmed",
  "amount",
  "bought",
  "pending",
  "percent",
];

function total(lines: CostPlanLine[], field: "currentAmount" | "projectedAmount") {
  const amounts = lines.map((line) => line[field]).filter((value) => value != null);
  return amounts.length ? vnd(amounts.reduce((sum, value) => sum + value, 0)) : vnd(null);
}

const lineKey = (line: CostPlanLine) => JSON.stringify([line.itemCode, line.unit]);

function PlanLines({
  lines,
  projected,
  quantitiesOnly = false,
}: {
  lines: CostPlanLine[];
  projected: boolean;
  quantitiesOnly?: boolean;
}) {
  const { t } = useI18n();
  const [sheet, setSheet] = useState("");
  const [group, setGroup] = useState("");
  const [search, setSearch] = useState("");
  // A large BOQ has hundreds of rows, so typing must not wait for them.
  const query = useDeferredValue(search);
  const [onlyOver, setOnlyOver] = useState(false);
  const [selectedKey, setSelectedKey] = useState<string>();
  const selected = selectedKey && lines.find((line) => lineKey(line) === selectedKey);
  const sheets = new Map<string, number>();
  const groups = new Map<string, string>();
  const sections = new Map<string, { label: string; rows: CostPlanLine[]; order: number }>();
  const otherGroups = {
    Variation: t("costPlan.group.variation"),
    Outside: t("costPlan.group.outside"),
  };
  for (const line of lines) {
    const boq = line.kind === "Boq";
    const sheetName = boq ? line.sheetName : null;
    const name = boq ? line.groupName : otherGroups[line.kind];
    if (sheetName && !sheets.has(sheetName)) sheets.set(sheetName, sheets.size);
    if (sheet && sheetName !== sheet) continue;
    const groupKey = boq ? `Boq:${name ?? ""}` : line.kind;
    if (name) groups.set(groupKey, name);
    if (group && groupKey !== group) continue;
    if (onlyOver && !line.overPlan) continue;
    if (query && !matchesAllTerms(`${line.itemCode} ${line.description}`, query)) continue;
    const key = boq ? JSON.stringify([sheetName, name]) : line.kind;
    if (!sections.has(key)) {
      const label = [sheetName, name].filter(Boolean).join(" / ") || t("costPlan.noGroup");
      const order = boq
        ? (sheets.get(sheetName) ?? lines.length)
        : lines.length + (line.kind === "Variation" ? 1 : 2);
      sections.set(key, { label, rows: [], order });
    }
    sections.get(key)!.rows.push(line);
  }

  const all = { value: "", label: t("common.all") };
  const headers = quantitiesOnly
    ? ["code", "description", "unit", "current", "bought", "pending", "percent"]
    : projected
      ? [...columns, "projected"]
      : columns;
  return (
    <ListPanelFrame
      toolbar={
        <div className="grid w-full min-w-0 items-end gap-3 sm:grid-cols-2 xl:grid-cols-4">
          <FieldScope className="min-w-0 space-y-2">
            <Label>{t("costPlan.sheet")}</Label>
            <SearchableSelect
              value={sheet}
              searchPlaceholder={t("common.search")}
              onChange={(value) => {
                setSheet(value);
                setGroup("");
              }}
              options={[all, ...Array.from(sheets.keys(), (value) => ({ value, label: value }))]}
            />
          </FieldScope>
          <FieldScope className="min-w-0 space-y-2">
            <Label>{t("costPlan.column.group")}</Label>
            <SearchableSelect
              value={group}
              searchPlaceholder={t("common.search")}
              onChange={setGroup}
              options={[all, ...Array.from(groups, ([value, label]) => ({ value, label }))]}
            />
          </FieldScope>
          <FieldScope className="min-w-0 space-y-2">
            <Label>{t("costPlan.search")}</Label>
            <Input
              type="search"
              className="pointer-coarse:min-h-11"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </FieldScope>
          <Label className="flex min-h-9 cursor-pointer items-center gap-2 pointer-coarse:min-h-11">
            <Checkbox checked={onlyOver} onCheckedChange={(value) => setOnlyOver(value === true)} />
            {t("costPlan.onlyOver")}
          </Label>
        </div>
      }
    >
      {sections.size === 0 ? (
        <PageNoMatches
          onClear={() => {
            setSheet("");
            setGroup("");
            setSearch("");
            setOnlyOver(false);
          }}
        />
      ) : (
        <Table
          aria-label={t(
            quantitiesOnly ? "procurement.tabs.resourceControl" : "procurement.tabs.boq",
          )}
          className="[&_td.text-right]:whitespace-nowrap [&_td.text-right]:font-mono [&_td]:px-2 [&_th]:px-2"
        >
          <TableHeader>
            <TableRow>
              {headers.map((key, index) => (
                <TableHead
                  key={key}
                  numeric={index >= 2}
                  sticky={key === "code"}
                  className="min-w-16 max-w-36 whitespace-normal bg-workspace py-2"
                >
                  {t(`costPlan.column.${key}`)}
                </TableHead>
              ))}
            </TableRow>
          </TableHeader>
          {[...sections]
            .sort(([, a], [, b]) => a.order - b.order)
            .map(([key, { label, rows }]) => (
              <TableBody key={key}>
                <TableRow className="bg-muted/60 font-semibold">
                  <TableHead
                    scope="rowgroup"
                    colSpan={quantitiesOnly ? headers.length : 6}
                    className="text-foreground"
                  >
                    {label}
                  </TableHead>
                  {!quantitiesOnly && (
                    <>
                      <TableCell numeric>{total(rows, "currentAmount")}</TableCell>
                      <TableCell colSpan={3} />
                    </>
                  )}
                  {projected && <TableCell numeric>{total(rows, "projectedAmount")}</TableCell>}
                </TableRow>
                {rows.map((line) => (
                  <TableRow
                    key={lineKey(line)}
                    onClick={() => setSelectedKey(lineKey(line))}
                    className="cursor-pointer"
                  >
                    <TableCell sticky className="min-w-24 max-w-36">
                      <Button
                        variant="link"
                        className="h-auto max-w-full whitespace-normal px-0 text-left font-mono underline [overflow-wrap:anywhere]"
                        aria-haspopup="dialog"
                      >
                        {line.itemCode}
                      </Button>
                      {line.overPlan && (
                        <p className="font-medium text-warning-strong">
                          {t("costPlan.warning.over")}
                        </p>
                      )}
                    </TableCell>
                    <TableCell className="min-w-48 sm:min-w-36">
                      {line.description}
                      {!quantitiesOnly && line.unit && (
                        <span className="text-muted-foreground"> ({line.unit})</span>
                      )}
                      {/* The quantity columns are off screen on a phone. */}
                      <div className="text-sm text-muted-foreground sm:hidden">
                        <p>
                          {t("costPlan.column.current")}: {number.format(line.currentQuantity)}
                        </p>
                        <p>
                          {t("costPlan.column.bought")}: {number.format(line.boughtQuantity)}
                        </p>
                      </div>
                      {!quantitiesOnly && line.mixedSources && (
                        <p className="text-sm text-warning-strong">{t("costPlan.warning.mixed")}</p>
                      )}
                    </TableCell>
                    {quantitiesOnly ? (
                      <TableCell>{line.unit}</TableCell>
                    ) : (
                      <>
                        <TableCell numeric>
                          {line.partialPrice ? (
                            <span className="font-sans text-warning-strong">
                              {t("costPlan.warning.missingPrice")}
                            </span>
                          ) : (
                            vnd(line.unitPrice)
                          )}
                        </TableCell>
                        <TableCell numeric>{number.format(line.originalQuantity)}</TableCell>
                      </>
                    )}
                    <TableCell numeric>{number.format(line.currentQuantity)}</TableCell>
                    {!quantitiesOnly && (
                      <>
                        <TableCell numeric>{number.format(line.unconfirmedQuantity)}</TableCell>
                        <TableCell numeric>{vnd(line.currentAmount)}</TableCell>
                      </>
                    )}
                    <TableCell numeric>{number.format(line.boughtQuantity)}</TableCell>
                    <TableCell numeric>{number.format(line.pendingQuantity)}</TableCell>
                    <TableCell numeric>
                      {line.percent == null
                        ? formatNumber(null)
                        : `${number.format(line.percent)}%`}
                    </TableCell>
                    {projected && (
                      <TableCell numeric>
                        {vnd(line.projectedAmount)}
                        {line.basis && (
                          <p className="whitespace-normal font-sans text-warning-strong">
                            {t(`projectProfit.costBasis.${line.basis}`)}
                          </p>
                        )}
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            ))}
        </Table>
      )}
      {selected && <LineContracts line={selected} onClose={() => setSelectedKey(undefined)} />}
    </ListPanelFrame>
  );
}

function LineContracts({ line, onClose }: { line: CostPlanLine; onClose: () => void }) {
  const { t } = useI18n();
  return (
    <Dialog
      open
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
    >
      <DialogContent className="max-w-3xl">
        <DialogHeader>
          <DialogTitle>{t("costPlan.contracts")}</DialogTitle>
          <DialogDescription>
            {line.itemCode} · {line.description} ({line.unit})
          </DialogDescription>
        </DialogHeader>
        {line.contracts == null ? (
          <p>{t("costPlan.noAccess")}</p>
        ) : !line.contracts.length ? (
          <p>{t("costPlan.noContracts")}</p>
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>{t("costPlan.number")}</TableHead>
                <TableHead>{t("costPlan.counterparty")}</TableHead>
                <TableHead>{t("procurement.field.status")}</TableHead>
                <TableHead numeric>{t("costPlan.ordered")}</TableHead>
                <TableHead numeric>{t("costPlan.delivered")}</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {line.contracts.map((contract) => (
                <TableRow key={contract.contractId}>
                  <TableCell className="font-mono">{contract.contractNumber}</TableCell>
                  <TableCell>{contract.counterparty}</TableCell>
                  <TableCell>
                    {t(
                      contract.signed
                        ? "costPlan.signed"
                        : contract.cancelled
                          ? "costPlan.cancelled"
                          : "costPlan.column.pending",
                    )}
                  </TableCell>
                  <TableCell numeric>{number.format(contract.ordered)}</TableCell>
                  <TableCell numeric>{number.format(contract.delivered)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </DialogContent>
    </Dialog>
  );
}
