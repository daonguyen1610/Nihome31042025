import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type ConstructionPreparationResponse,
  type MasterDataOption,
} from "@/services/adminApi";

const PERMIT_CONDITION = "valid required permits";

// The server names each unmet condition with a fixed English string.
const CONDITION_KEYS: Record<string, string> = {
  "published CM schedule baseline": "cmSchedule.readiness",
  "published WBS baseline evidence": "construction.cm.condition.wbsBaseline",
  "published schedule baseline evidence": "construction.cm.condition.scheduleBaseline",
  "published S-curve baseline evidence": "construction.cm.condition.sCurveBaseline",
  "approved BCH organization evidence": "construction.cm.condition.bchOrganization",
  "approved resource plan evidence": "construction.cm.condition.resourcePlan",
  "locked budget baseline": "construction.cm.condition.budgetBaseline",
  "signed upstream construction contract": "construction.cm.condition.upstreamContract",
  "released IFC": "construction.cm.condition.releasedIfc",
  [PERMIT_CONDITION]: "construction.cm.condition.permits",
  "quality plan evidence": "construction.cm.condition.qualityPlan",
  "site handover evidence": "construction.cm.condition.siteHandover",
  "approved method statement evidence": "construction.cm.condition.methodStatement",
  "approved HSE plan evidence": "construction.cm.condition.hsePlan",
};

export function CmReadinessBlockers({
  preparation,
}: {
  preparation: ConstructionPreparationResponse;
}) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const [permitTypes, setPermitTypes] = useState<MasterDataOption[]>([]);
  const canOpenPermits = has(ADMIN_PERMS.permits);
  // Permits gate only the start, so a started project shows none.
  const conditions = preparation.missingConditions.filter(
    (condition) => condition !== PERMIT_CONDITION || preparation.status !== "InConstruction",
  );
  const permits = preparation.blockingPermits;

  useEffect(() => {
    if (permits.length === 0) return;
    let active = true;
    void adminApi
      .getMasterDataOptions("permit_type", lang)
      .then(({ data }) => {
        if (active) setPermitTypes(data);
      })
      .catch(() => undefined);
    return () => {
      active = false;
    };
  }, [lang, permits.length]);

  if (conditions.length === 0) return null;

  const permitLink = (href: string, label: string) =>
    canOpenPermits ? (
      <Link to={href} className="font-medium underline underline-offset-2">
        {label}
      </Link>
    ) : (
      <span className="font-medium">{label}</span>
    );

  return (
    <div className="rounded-lg border border-warning/40 bg-warning-soft p-4">
      <h3 className="font-medium text-warning-strong">{t("construction.cm.blockers")}</h3>
      <ul className="mt-2 list-disc space-y-1 break-words pl-5 text-sm text-warning-strong">
        {conditions.map((condition) => (
          <li key={condition}>
            {CONDITION_KEYS[condition] ? t(CONDITION_KEYS[condition]) : condition}
            {condition === PERMIT_CONDITION && (
              <ul data-testid="cm-blocking-permits" className="mt-1 list-[circle] space-y-1 pl-5">
                {permits.length === 0 && (
                  <li>{permitLink("/admin/permits", t("construction.cm.permit.none"))}</li>
                )}
                {permits.map((permit) => (
                  <li key={permit.id}>
                    {permitLink(
                      `/admin/permits?permitId=${permit.id}`,
                      permitTypes.find((type) => type.code === permit.permitTypeCode)?.name ??
                        permit.permitTypeCode,
                    )}
                    {": "}
                    {permit.reason !== "Expired"
                      ? t("construction.cm.permit.notIssued")
                      : permit.expiresAt
                        ? t("construction.cm.permit.expiredOn", {
                            date: formatDate(permit.expiresAt, lang),
                          })
                        : t("construction.cm.permit.expired")}
                  </li>
                ))}
              </ul>
            )}
          </li>
        ))}
      </ul>
    </div>
  );
}
